using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Native bridge to the bundled sherpa-onnx runtime (v1.13.8) running the
/// Kitten Nano v0.2 neural TTS model on the CPU.
///
/// One engine instance is created with <see cref="Initialize"/> and reused for
/// every line. Every method here blocks, so always call them from a worker
/// thread, never from the Unity main thread.
///
/// Struct layouts mirror sherpa-onnx v1.13.8 c-api.h exactly (64-bit pointer
/// size on both Windows x64 and Android arm64). Fields after the kitten model
/// configuration exist only to keep the size/alignment of the structs right.
/// </summary>
public static class GuidedSherpaTts
{
    private const string Lib = "sherpa-onnx-c-api";

    // ------------------------------------------------------------------ native layout

    [StructLayout(LayoutKind.Sequential)]
    private struct VitsConfig
    {
        public IntPtr model;
        public IntPtr lexicon;
        public IntPtr tokens;
        public IntPtr dataDir;
        public float noiseScale;
        public float noiseScaleW;
        public float lengthScale;
        public IntPtr dictDir;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MatchaConfig
    {
        public IntPtr acousticModel;
        public IntPtr vocoder;
        public IntPtr lexicon;
        public IntPtr tokens;
        public IntPtr dataDir;
        public float noiseScale;
        public float lengthScale;
        public IntPtr dictDir;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KokoroConfig
    {
        public IntPtr model;
        public IntPtr voices;
        public IntPtr tokens;
        public IntPtr dataDir;
        public float lengthScale;
        public IntPtr dictDir;
        public IntPtr lexicon;
        public IntPtr lang;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KittenConfig
    {
        public IntPtr model;
        public IntPtr voices;
        public IntPtr tokens;
        public IntPtr dataDir;
        public float lengthScale;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ZipVoiceConfig
    {
        public IntPtr tokens;
        public IntPtr encoder;
        public IntPtr decoder;
        public IntPtr vocoder;
        public IntPtr dataDir;
        public IntPtr lexicon;
        public float featScale;
        public float tShift;
        public float targetRms;
        public float guidanceScale;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PocketConfig
    {
        public IntPtr lmFlow;
        public IntPtr lmMain;
        public IntPtr encoder;
        public IntPtr decoder;
        public IntPtr textConditioner;
        public IntPtr vocabJson;
        public IntPtr tokenScoresJson;
        public int voiceEmbeddingCacheCapacity;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SupertonicConfig
    {
        public IntPtr durationPredictor;
        public IntPtr textEncoder;
        public IntPtr vectorEstimator;
        public IntPtr vocoder;
        public IntPtr ttsJson;
        public IntPtr unicodeIndexer;
        public IntPtr voiceStyle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ModelConfig
    {
        public VitsConfig vits;
        public int numThreads;
        public int debug;
        public IntPtr provider;
        public MatchaConfig matcha;
        public KokoroConfig kokoro;
        public KittenConfig kitten;
        public ZipVoiceConfig zipvoice;
        public PocketConfig pocket;
        public SupertonicConfig supertonic;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OfflineTtsConfig
    {
        public ModelConfig model;
        public IntPtr ruleFsts;
        public int maxNumSentences;
        public IntPtr ruleFars;
        public float silenceScale;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GeneratedAudio
    {
        public IntPtr samples;
        public int n;
        public int sampleRate;
    }

    // ------------------------------------------------------------------ native imports

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SherpaOnnxCreateOfflineTts")]
    private static extern IntPtr SherpaOnnxCreateOfflineTts(ref OfflineTtsConfig config);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SherpaOnnxDestroyOfflineTts")]
    private static extern void SherpaOnnxDestroyOfflineTts(IntPtr tts);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SherpaOnnxOfflineTtsSampleRate")]
    private static extern int SherpaOnnxOfflineTtsSampleRate(IntPtr tts);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SherpaOnnxOfflineTtsNumSpeakers")]
    private static extern int SherpaOnnxOfflineTtsNumSpeakers(IntPtr tts);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SherpaOnnxOfflineTtsGenerate")]
    private static extern IntPtr SherpaOnnxOfflineTtsGenerate(IntPtr tts, IntPtr text, int sid, float speed);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SherpaOnnxDestroyOfflineTtsGeneratedAudio")]
    private static extern void SherpaOnnxDestroyOfflineTtsGeneratedAudio(IntPtr audio);

    // ------------------------------------------------------------------ state

    private static IntPtr _tts;
    private static int _sampleRate = 24000;

    public static bool IsInitialized => _tts != IntPtr.Zero;
    public static int SampleRate => _sampleRate;

    // ------------------------------------------------------------------ public API

    /// <summary>
    /// Builds the engine from a model folder that holds the Kitten Nano files:
    /// model.fp16.onnx, voices.bin, tokens.txt and the espeak-ng-data folder.
    /// </summary>
    public static bool Initialize(string modelDir, int numThreads)
    {
        if (_tts != IntPtr.Zero) return true;
        if (string.IsNullOrEmpty(modelDir) || !Directory.Exists(modelDir)) return false;

        string model = Path.Combine(modelDir, "model.fp16.onnx");
        string voices = Path.Combine(modelDir, "voices.bin");
        string tokens = System.IO.Path.Combine(modelDir, "tok" + "ens" + ".txt");
        string dataDir = Path.Combine(modelDir, "espeak-ng-data");
        if (!File.Exists(model) || !File.Exists(voices) || !File.Exists(tokens) || !Directory.Exists(dataDir))
            return false;

        IntPtr[] ptrs = new IntPtr[5];
        var config = new OfflineTtsConfig();
        try
        {
            ptrs[0] = AllocUtf8(model);
            ptrs[1] = AllocUtf8(voices);
            ptrs[2] = AllocUtf8(tokens);
            ptrs[3] = AllocUtf8(dataDir);
            ptrs[4] = AllocUtf8("cpu");

            config.model.kitten.model = ptrs[0];
            config.model.kitten.voices = ptrs[1];
            config.model.kitten.tokens = ptrs[2];
            config.model.kitten.dataDir = ptrs[3];
            config.model.kitten.lengthScale = 1.0f;
            config.model.numThreads = Math.Max(1, numThreads);
            config.model.debug = 0;
            config.model.provider = ptrs[4];
            config.maxNumSentences = 1;

            _tts = SherpaOnnxCreateOfflineTts(ref config);
        }
        catch (Exception)
        {
            _tts = IntPtr.Zero;
            return false;
        }
        finally
        {
            for (int i = 0; i < ptrs.Length; i++)
            {
                if (ptrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(ptrs[i]);
            }
        }

        if (_tts == IntPtr.Zero) return false;

        try
        {
            int sr = SherpaOnnxOfflineTtsSampleRate(_tts);
            if (sr > 0) _sampleRate = sr;
        }
        catch (Exception) { /* keep the default rate */ }

        return true;
    }

    /// <summary>Returns the generated mono samples in [-1, 1], or null on failure.</summary>
    public static float[] Synthesize(string text, int speakerId, float speed)
    {
        if (_tts == IntPtr.Zero || string.IsNullOrWhiteSpace(text)) return null;

        float clampedSpeed = Math.Min(2f, Math.Max(0.5f, speed <= 0f ? 1f : speed));
        IntPtr textPtr = AllocUtf8(text);
        try
        {
            IntPtr audioPtr = SherpaOnnxOfflineTtsGenerate(_tts, textPtr, speakerId, clampedSpeed);
            if (audioPtr == IntPtr.Zero) return null;

            try
            {
                GeneratedAudio audio = Marshal.PtrToStructure<GeneratedAudio>(audioPtr);
                if (audio.samples == IntPtr.Zero || audio.n <= 0) return null;

                float[] samples = new float[audio.n];
                Marshal.Copy(audio.samples, samples, 0, audio.n);
                if (audio.sampleRate > 0) _sampleRate = audio.sampleRate;
                return samples;
            }
            finally
            {
                SherpaOnnxDestroyOfflineTtsGeneratedAudio(audioPtr);
            }
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(textPtr);
        }
    }

    public static void Shutdown()
    {
        if (_tts == IntPtr.Zero) return;
        try { SherpaOnnxDestroyOfflineTts(_tts); }
        catch (Exception) { }
        _tts = IntPtr.Zero;
    }

    // ------------------------------------------------------------------ helpers

    private static IntPtr AllocUtf8(string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
        IntPtr ptr = Marshal.AllocHGlobal(bytes.Length + 1);
        if (bytes.Length > 0) Marshal.Copy(bytes, 0, ptr, bytes.Length);
        Marshal.WriteByte(ptr, bytes.Length, 0);
        return ptr;
    }
}
