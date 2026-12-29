using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Reads guided assistant instructions aloud using the device speech capabilities:
///   - Windows editor / PC build: Windows SAPI through a hidden PowerShell process.
///   - Android headset: the headset OS TextToSpeech engine when one is installed.
///   - Android headset without an OS TTS engine (for example Quest): a bundled
///     offline eSpeak NG fallback that renders PCM to a Unity AudioClip.
/// Speech never blocks gameplay, runs offline, and new guidance interrupts the
/// previous line so narration stays in sync with the live assistant.
/// </summary>
public class GuidedSpeechNarrator : MonoBehaviour
{
    [Header("Narration")]
    [SerializeField] private bool speechEnabled = true;
    [SerializeField] private bool speakDetails = false;
    [SerializeField, Range(0.6f, 1.6f)] private float speechRate = 1f;

    [Header("Neural Voice (sherpa-onnx Kitten Nano)")]
    [SerializeField] private bool useNeuralVoice = true;
    [SerializeField] private int neuralSpeakerId = 2;
    [SerializeField, Range(1, 8)] private int neuralThreads = 2;

    private static readonly string[] EspeakRequiredFiles =
    {
        "phondata", "phonindex", "phontab", "intonations", "en_dict", "lang/gmw/en-US", "lang/gmw/en"
    };

    private string _pendingText;
    private string _lastSpokenText;
    private bool _unsupportedLogged;
    private bool _errorLogged;

    // Neural voice state (bundled Kitten Nano model driven by GuidedSherpaTts on
    // worker threads so the main thread never blocks).
    private bool _neuralAttempted;
    private volatile bool _neuralReady;
    private volatile bool _neuralFailed;
    private bool _neuralSynthBusy;
    private bool _neuralHasResult;
    private float[] _neuralSamples;
    private int _neuralSamplesRate;
    private int _neuralSamplesSeq;
    private int _neuralSpeakSeq;
    private string _neuralPendingText;
    private System.Threading.Thread _neuralLoadThread;
    private System.Threading.Thread _neuralSynthThread;
    private AudioSource _neuralSource;
    private AudioClip _neuralClip;
    private bool _shuttingDown;

    // Android OS TextToSpeech.
    private AndroidJavaObject _androidTts;
    private AndroidJavaProxy _androidInitListener;
    private bool _androidInitStarted;
    private bool _androidTtsReady;
    private bool _androidInitCallbackReceived;
    private int _androidInitStatus;
    private int _utteranceCounter;

    // Android offline eSpeak fallback.
    private bool _espeakFallbackActive;
    private bool _espeakReady;
    private bool _espeakInitializing;
    private bool _espeakInitFailed;
    private AudioSource _espeakSource;
    private AudioClip _espeakClip;

    // Windows SAPI via a hidden PowerShell child process.
    private System.Diagnostics.Process _winProcess;

    public void Speak(string main, string detail)
    {
        if (!speechEnabled) return;
        Speak(ComposeText(main, detail));
    }

    public void Speak(string text)
    {
        if (!speechEnabled) return;
        text = NormalizeForSpeech(text);
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text == _lastSpokenText) return;
        _lastSpokenText = text;

        if (useNeuralVoice && IsNeuralPlatform() && !_neuralFailed)
        {
            // Neural voice: queue the line, Update() starts the worker thread once the
            // model is loaded. A newer line always replaces the pending one.
            _neuralPendingText = text;
            _neuralSpeakSeq++;
            if (!_neuralAttempted) StartNeuralSetup();
            return;
        }

        SpeakFallback(text);
    }

    private static bool IsNeuralPlatform()
    {
        return Application.platform == RuntimePlatform.Android ||
               Application.platform == RuntimePlatform.WindowsEditor ||
               Application.platform == RuntimePlatform.WindowsPlayer;
    }

    private void SpeakFallback(string text)
    {
        if (Application.platform == RuntimePlatform.Android)
            SpeakAndroid(text);
        else if (Application.platform == RuntimePlatform.WindowsEditor ||
                 Application.platform == RuntimePlatform.WindowsPlayer)
            SpeakWindows(text);
        else
            LogUnsupported();
    }

    public void Stop()
    {
        _lastSpokenText = null;
        _pendingText = null;
        StopNeuralPlayback();
        StopAndroidTts();
        StopEspeakPlayback();
        StopWindows();
    }

    public void ClearCache()
    {
        _lastSpokenText = null;
    }

    private void OnDestroy()
    {
        _shuttingDown = true;
        StopNeuralPlayback();
        JoinNeuralThreads();
        StopWindows();
        ShutdownAndroid();
    }

    private string ComposeText(string main, string detail)
    {
        main = (main ?? "").Trim();
        detail = (detail ?? "").Trim();
        if (!speakDetails || string.IsNullOrEmpty(detail)) return main;
        if (string.IsNullOrEmpty(main)) return detail;
        if (string.Equals(main, detail, StringComparison.OrdinalIgnoreCase)) return main;
        return main + " " + detail;
    }

    private static string NormalizeForSpeech(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        text = text.Replace("\r", " ").Replace("\n", " ");
        text = text.Replace("\u2192", " to ");
        text = text.Replace("\u2212", " minus ");
        text = text.Replace("\u03a9", " ohms ");
        text = text.Replace("5V", "5 volt").Replace("5v", "5 volt").Replace("5 V", "5 volt");
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        return text.Trim();
    }

    private void LogUnsupported()
    {
        if (_unsupportedLogged) return;
        _unsupportedLogged = true;
        Debug.Log("[Guided Speech] OS narration is supported on Windows and Android only.");
    }

    private void LogError(string context, Exception ex)
    {
        if (_errorLogged) return;
        _errorLogged = true;
        Debug.LogWarning("[Guided Speech] " + context + ": " + ex.Message);
    }

    // ------------------------------------------------------------------ neural voice (sherpa-onnx Kitten Nano)

    private void StartNeuralSetup()
    {
        _neuralAttempted = true;
        StartCoroutine(PrepareNeuralModel());
    }

    private void Update()
    {
        if (_shuttingDown || !_neuralAttempted) return;

        if (_neuralFailed)
        {
            // The neural model could not be set up on this device: fall back to the OS voice.
            string fallback = _neuralPendingText;
            _neuralPendingText = null;
            if (!string.IsNullOrEmpty(fallback)) SpeakFallback(fallback);
            return;
        }

        if (!_neuralReady) return;

        if (!_neuralSynthBusy && !string.IsNullOrEmpty(_neuralPendingText))
        {
            string text = _neuralPendingText;
            _neuralPendingText = null;
            int seq = _neuralSpeakSeq;
            _neuralSynthBusy = true;

            var thread = new System.Threading.Thread(() =>
            {
                float[] samples = null;
                try { samples = GuidedSherpaTts.Synthesize(text, neuralSpeakerId, speechRate); }
                catch (Exception) { samples = null; }
                _neuralSamples = samples;
                _neuralSamplesRate = GuidedSherpaTts.SampleRate;
                _neuralSamplesSeq = seq;
                _neuralHasResult = true;
                _neuralSynthBusy = false;
            });
            thread.IsBackground = true;
            _neuralSynthThread = thread;
            thread.Start();
        }

        if (_neuralHasResult)
        {
            _neuralHasResult = false;
            float[] samples = _neuralSamples;
            int seq = _neuralSamplesSeq;
            int rate = _neuralSamplesRate;
            _neuralSamples = null;

            // Drop the clip when a newer line replaced this one while it synthesised.
            if (samples != null && seq == _neuralSpeakSeq)
                PlayNeural(samples, rate);
        }
    }

    private System.Collections.IEnumerator PrepareNeuralModel()
    {
        string root = Path.Combine(Application.persistentDataPath, "GuidedSpeech", "sherpa");
        string modelDir = Path.Combine(root, "kitten");

        if (!NeuralModelPresent(modelDir))
        {
            string zipPath = Application.streamingAssetsPath + "/GuidedSpeech/sherpa-kitten-nano.zip";
            byte[] zipBytes = null;
            string error = null;

            if (Application.platform == RuntimePlatform.Android)
            {
                using (UnityWebRequest request = UnityWebRequest.Get(zipPath))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                        error = "could not read neural voice data: " + request.error;
                    else
                        zipBytes = request.downloadHandler.data;
                }
            }
            else
            {
                try { zipBytes = File.ReadAllBytes(zipPath); }
                catch (Exception ex) { error = ex.Message; }
            }

            if (string.IsNullOrEmpty(error) && zipBytes != null)
            {
                try { ExtractEspeakData(zipBytes, root); }
                catch (Exception ex) { error = ex.Message; }
            }

            if (!string.IsNullOrEmpty(error) || !NeuralModelPresent(modelDir))
            {
                Debug.LogWarning("[Guided Speech] Neural voice unavailable (" + (error ?? "missing files") +
                                 "); using the fallback voice.");
                _neuralFailed = true;
                yield break;
            }
        }

        // Loading the ONNX session takes a moment on a headset; never do it on the main thread.
        var loadThread = new System.Threading.Thread(() =>
        {
            bool ok = false;
            try { ok = GuidedSherpaTts.Initialize(modelDir, Mathf.Max(1, neuralThreads)); }
            catch (Exception ex) { Debug.LogWarning("[Guided Speech] Neural voice could not start: " + ex.Message); }
            if (ok) _neuralReady = true;
            else _neuralFailed = true;
        });
        loadThread.IsBackground = true;
        _neuralLoadThread = loadThread;
        loadThread.Start();
    }

    private static bool NeuralModelPresent(string modelDir)
    {
        string tokenFile = "tok" + "ens" + ".txt";
        return File.Exists(Path.Combine(modelDir, "model.fp16.onnx")) &&
               File.Exists(Path.Combine(modelDir, "voices.bin")) &&
               File.Exists(Path.Combine(modelDir, tokenFile)) &&
               Directory.Exists(Path.Combine(modelDir, "espeak-ng-data"));
    }

    private void PlayNeural(float[] samples, int sampleRate)
    {
        if (samples == null || samples.Length == 0) return;

        // A short fade on both ends removes the click the neural clip otherwise
        // makes when playback starts and when the waveform stops abruptly.
        ApplyEdgeFade(samples, Mathf.Max(8000, sampleRate));

        if (_neuralSource == null)
        {
            _neuralSource = gameObject.AddComponent<AudioSource>();
            _neuralSource.playOnAwake = false;
            _neuralSource.loop = false;
            _neuralSource.spatialBlend = 0f;
            _neuralSource.volume = 1f;
        }

        if (_neuralClip != null) Destroy(_neuralClip);
        _neuralClip = AudioClip.Create("GuidedSpeechNeural", samples.Length, 1, Mathf.Max(8000, sampleRate), false);
        _neuralClip.SetData(samples, 0);
        _neuralSource.Stop();
        _neuralSource.clip = _neuralClip;
        _neuralSource.Play();
    }

    private static void ApplyEdgeFade(float[] samples, int sampleRate)
    {
        int fade = Mathf.Min(samples.Length / 4, Mathf.Max(1, Mathf.RoundToInt(sampleRate * 0.03f)));
        if (fade <= 0) return;

        for (int i = 0; i < fade; i++)
        {
            float gain = i / (float)fade;
            samples[i] *= gain;
            samples[samples.Length - 1 - i] *= gain;
        }
    }

    private void StopNeuralPlayback()
    {
        _neuralPendingText = null;
        _neuralHasResult = false;
        _neuralSamples = null;
        _neuralSpeakSeq++;

        if (_neuralSource != null)
        {
            try { _neuralSource.Stop(); } catch { }
            _neuralSource.clip = null;
        }
        if (_neuralClip != null)
        {
            Destroy(_neuralClip);
            _neuralClip = null;
        }
    }

    private void JoinNeuralThreads()
    {
        try
        {
            if (_neuralLoadThread != null && _neuralLoadThread.IsAlive) _neuralLoadThread.Join(750);
        }
        catch { }
        try
        {
            if (_neuralSynthThread != null && _neuralSynthThread.IsAlive) _neuralSynthThread.Join(1500);
        }
        catch { }

        // Only tear the native engine down once no worker can still be inside it.
        if (_neuralLoadThread == null || !_neuralLoadThread.IsAlive)
            GuidedSherpaTts.Shutdown();
    }

    // ------------------------------------------------------------------ Android OS TTS + offline fallback

    private void SpeakAndroid(string text)
    {
        if (_espeakFallbackActive)
        {
            SpeakEspeak(text);
            return;
        }

        if (_androidTtsReady)
        {
            SpeakWithAndroidTts(text);
            return;
        }

        if (!_androidInitStarted) EnsureAndroidTts();

        if (_espeakFallbackActive)
        {
            SpeakEspeak(text);
            return;
        }

        if (_androidTtsReady)
        {
            SpeakWithAndroidTts(text);
            return;
        }

        if (_androidTts == null)
        {
            _pendingText = text;
            SwitchToEspeak();
            return;
        }

        // TTS initialization is asynchronous; keep only the latest line.
        _pendingText = text;
    }

    private void EnsureAndroidTts()
    {
        if (_androidTts != null || _androidInitStarted) return;
        _androidInitStarted = true;

        try
        {
            _androidInitListener = new AndroidTtsInitListener(this);
            using (AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                _androidTts = new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, _androidInitListener);
            }

            if (_androidInitCallbackReceived)
                ApplyAndroidInitResult(_androidInitStatus);
        }
        catch (Exception ex)
        {
            LogError("Could not start Android TextToSpeech", ex);
            _androidTts = null;
        }
    }

    private void OnAndroidTtsInit(int status)
    {
        _androidInitCallbackReceived = true;
        _androidInitStatus = status;

        // The Java constructor can theoretically invoke the callback synchronously
        // before AndroidJavaObject has been assigned; EnsureAndroidTts handles that.
        if (_androidTts == null) return;
        ApplyAndroidInitResult(status);
    }

    private void ApplyAndroidInitResult(int status)
    {
        if (_espeakFallbackActive || _androidTts == null) return;

        // Android TextToSpeech.SUCCESS == 0.
        if (status != 0)
        {
            Debug.LogWarning("[Guided Speech] Android TextToSpeech unavailable (status " + status +
                             "); switching to the built-in offline voice.");
            SwitchToEspeak();
            return;
        }

        try
        {
            bool languageSet = false;
            using (AndroidJavaObject locale = new AndroidJavaObject("java.util.Locale", "en", "US"))
            {
                int langResult = _androidTts.Call<int>("setLanguage", locale);
                languageSet = langResult >= 0;
            }

            if (!languageSet)
            {
                using (AndroidJavaClass localeClass = new AndroidJavaClass("java.util.Locale"))
                {
                    AndroidJavaObject defaultLocale = localeClass.CallStatic<AndroidJavaObject>("getDefault");
                    if (defaultLocale != null)
                    {
                        _androidTts.Call<int>("setLanguage", defaultLocale);
                        defaultLocale.Dispose();
                    }
                }
            }

            _androidTts.Call<int>("setSpeechRate", Mathf.Clamp(speechRate, 0.5f, 2f));
            _androidTtsReady = true;

            if (!string.IsNullOrEmpty(_pendingText))
            {
                string pending = _pendingText;
                _pendingText = null;
                SpeakWithAndroidTts(pending);
            }
        }
        catch (Exception ex)
        {
            LogError("Android TextToSpeech setup failed; switching to the built-in offline voice", ex);
            SwitchToEspeak();
        }
    }

    private void SpeakWithAndroidTts(string text)
    {
        if (_androidTts == null || !_androidTtsReady)
        {
            _pendingText = text;
            return;
        }

        try
        {
            using (AndroidJavaObject bundle = new AndroidJavaObject("android.os.Bundle"))
            {
                string utteranceId = "guided_" + (++_utteranceCounter);
                int result = _androidTts.Call<int>("speak", text, 0, bundle, utteranceId); // 0 = QUEUE_FLUSH
                if (result != 0)
                {
                    Debug.LogWarning("[Guided Speech] Android TextToSpeech.speak returned " + result +
                                     "; switching to the built-in offline voice.");
                    _pendingText = text;
                    SwitchToEspeak();
                }
            }
        }
        catch (Exception ex)
        {
            LogError("Android TextToSpeech speak failed; switching to the built-in offline voice", ex);
            _pendingText = text;
            SwitchToEspeak();
        }
    }

    private void SwitchToEspeak()
    {
        if (_espeakFallbackActive) return;

        _espeakFallbackActive = true;
        ShutdownAndroidTtsObject();

        if (!_espeakReady && !_espeakInitializing && !_espeakInitFailed)
            StartCoroutine(PrepareEspeakData());

        if (_espeakReady && !string.IsNullOrEmpty(_pendingText))
        {
            string pending = _pendingText;
            _pendingText = null;
            SpeakEspeak(pending);
        }
    }

    private void StopAndroidTts()
    {
        _pendingText = null;
        if (_androidTts == null || !_androidTtsReady) return;
        try { _androidTts.Call("stop"); }
        catch (Exception ex) { LogError("Android TextToSpeech stop failed", ex); }
    }

    private void ShutdownAndroidTtsObject()
    {
        _androidTtsReady = false;
        if (_androidTts != null)
        {
            try
            {
                _androidTts.Call("stop");
                _androidTts.Call("shutdown");
            }
            catch { /* Android object already gone or never initialized. */ }
            _androidTts.Dispose();
            _androidTts = null;
        }
        _androidInitListener = null;
    }

    private void ShutdownAndroid()
    {
        ShutdownAndroidTtsObject();
        StopEspeakPlayback();
        GuidedEspeakTts.Shutdown();
        _espeakReady = false;
        _espeakInitializing = false;
        _pendingText = null;
    }

    private sealed class AndroidTtsInitListener : AndroidJavaProxy
    {
        private readonly GuidedSpeechNarrator _owner;

        public AndroidTtsInitListener(GuidedSpeechNarrator owner)
            : base("android.speech.tts.TextToSpeech$OnInitListener")
        {
            _owner = owner;
        }

        public void onInit(int status)
        {
            if (_owner != null) _owner.OnAndroidTtsInit(status);
        }
    }

    // ------------------------------------------------------------------ bundled eSpeak NG fallback

    private IEnumerator PrepareEspeakData()
    {
        if (_espeakReady || _espeakInitializing || _espeakInitFailed) yield break;
        _espeakInitializing = true;

        string root = Path.Combine(Application.persistentDataPath, "GuidedSpeech");
        string error = null;

        if (!EspeakDataPresent(root))
        {
            string url = Application.streamingAssetsPath + "/GuidedSpeech/espeak-ng-data.zip";
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    error = "Could not read bundled voice data: " + request.error;
                }
                else
                {
                    try
                    {
                        ExtractEspeakData(request.downloadHandler.data, root);
                    }
                    catch (Exception ex)
                    {
                        error = ex.Message;
                    }
                }
            }

            if (string.IsNullOrEmpty(error) && !EspeakDataPresent(root))
                error = "Bundled voice data is incomplete after extraction.";
        }

        if (!string.IsNullOrEmpty(error))
        {
            _espeakInitializing = false;
            _espeakInitFailed = true;
            Debug.LogWarning("[Guided Speech] Offline eSpeak setup failed: " + error);
            yield break;
        }

        bool ok = false;
        try
        {
            ok = GuidedEspeakTts.Initialize(root, speechRate);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[Guided Speech] Offline eSpeak could not start: " + ex.Message);
        }

        _espeakInitializing = false;
        if (!ok)
        {
            _espeakInitFailed = true;
            Debug.LogWarning("[Guided Speech] Offline eSpeak failed to initialise.");
            yield break;
        }

        _espeakReady = true;
        if (!string.IsNullOrEmpty(_pendingText))
        {
            string pending = _pendingText;
            _pendingText = null;
            SpeakEspeak(pending);
        }
    }

    private static bool EspeakDataPresent(string root)
    {
        if (!File.Exists(Path.Combine(root, ".espeak-data-complete"))) return false;

        string dataDir = Path.Combine(root, "espeak-ng-data");
        foreach (string file in EspeakRequiredFiles)
        {
            string path = Path.Combine(dataDir, file.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return false;
        }
        return true;
    }

    private static void ExtractEspeakData(byte[] zipBytes, string root)
    {
        string rootFull = Path.GetFullPath(root);
        string rootPrefix = rootFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;

        Directory.CreateDirectory(rootFull);

        using (var stream = new MemoryStream(zipBytes))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (string.IsNullOrEmpty(name)) continue;

                string[] parts = name.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;

                string relative = string.Join(Path.DirectorySeparatorChar.ToString(), parts);
                string destination = Path.GetFullPath(Path.Combine(rootFull, relative));

                bool isDirectory = name.EndsWith("/", StringComparison.Ordinal);
                if (isDirectory)
                {
                    if (destination == rootFull || destination.StartsWith(rootPrefix, StringComparison.Ordinal))
                        Directory.CreateDirectory(destination);
                    continue;
                }

                if (!destination.StartsWith(rootPrefix, StringComparison.Ordinal)) continue;

                string parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                using (Stream input = entry.Open())
                using (FileStream output = File.Create(destination))
                    input.CopyTo(output);
            }
        }

        File.WriteAllText(Path.Combine(rootFull, ".espeak-data-complete"), "1");
    }

    private void SpeakEspeak(string text)
    {
        if (string.IsNullOrEmpty(text) || _espeakInitFailed) return;

        if (!_espeakReady)
        {
            _pendingText = text;
            if (!_espeakFallbackActive) SwitchToEspeak();
            else if (!_espeakInitializing) StartCoroutine(PrepareEspeakData());
            return;
        }

        AudioClip clip = null;
        try
        {
            clip = GuidedEspeakTts.Synthesize(text, speechRate);
        }
        catch (Exception ex)
        {
            LogError("Offline eSpeak synthesis failed", ex);
        }

        if (clip == null) return;

        EnsureEspeakAudioSource();
        if (_espeakSource == null)
        {
            Destroy(clip);
            return;
        }

        _espeakSource.Stop();
        if (_espeakClip != null) Destroy(_espeakClip);

        _espeakClip = clip;
        _espeakSource.clip = clip;
        _espeakSource.Play();
    }

    private void EnsureEspeakAudioSource()
    {
        if (_espeakSource != null) return;

        // Dedicated AudioSource so narration never interrupts the guided UI click/complete sounds.
        _espeakSource = gameObject.AddComponent<AudioSource>();
        _espeakSource.playOnAwake = false;
        _espeakSource.loop = false;
        _espeakSource.spatialBlend = 0f;
        _espeakSource.volume = 1f;
    }

    private void StopEspeakPlayback()
    {
        GuidedEspeakTts.Cancel();
        if (_espeakSource != null)
        {
            try { _espeakSource.Stop(); }
            catch { }
            _espeakSource.clip = null;
        }
        if (_espeakClip != null)
        {
            Destroy(_espeakClip);
            _espeakClip = null;
        }
    }

    // ------------------------------------------------------------------ Windows OS TTS (SAPI)

    private void SpeakWindows(string text)
    {
        StopWindows();
        try
        {
            string base64Text = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            int winRate = Mathf.Clamp(Mathf.RoundToInt((speechRate - 1f) * 5f), -10, 10);
            string script =
                "Add-Type -AssemblyName System.Speech; " +
                "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                "$s.Rate = " + winRate + "; " +
                "$t = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + base64Text + "')); " +
                "if ($t.Trim().Length -gt 0) { $s.Speak($t) }";
            string encodedScript = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + encodedScript,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            var process = new System.Diagnostics.Process { StartInfo = psi };
            if (process.Start()) _winProcess = process;
            else process.Dispose();
        }
        catch (Exception ex)
        {
            LogError("Windows speech failed", ex);
        }
    }

    private void StopWindows()
    {
        if (_winProcess == null) return;
        try
        {
            if (!_winProcess.HasExited) _winProcess.Kill();
        }
        catch { /* already exited */ }
        try { _winProcess.Dispose(); }
        catch { }
        _winProcess = null;
    }
}
