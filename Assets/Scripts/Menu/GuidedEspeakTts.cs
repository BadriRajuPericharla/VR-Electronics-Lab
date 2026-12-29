using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

/// <summary>
/// Small native bridge to the bundled eSpeak NG engine (arm64-v8a) used as an
/// on-device offline fallback when a headset has no Android TextToSpeech engine.
/// The library is called directly through P/Invoke; synthesized PCM is turned into
/// an AudioClip and played through a normal Unity AudioSource.
/// </summary>
public static class GuidedEspeakTts
{
    private const int AudioOutputSynchronous = 2;
    private const int InitializeDontExit = 0x8000;
    private const int CharsUtf8 = 1;
    private const int PositionCharacter = 1;
    private const int ParameterRate = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct EspeakVoice
    {
        public IntPtr name;
        public IntPtr languages;
        public IntPtr identifier;
        public byte gender;
        public byte age;
        public byte variant;
        public byte xx1;
        public int score;
        public IntPtr spare;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SynthCallback(IntPtr wav, int numsamples, IntPtr events);

    [DllImport("espeak-ng", EntryPoint = "espeak_Initialize", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_Initialize(int output, int buflength, IntPtr path, int options);

    [DllImport("espeak-ng", EntryPoint = "espeak_SetSynthCallback", CallingConvention = CallingConvention.Cdecl)]
    private static extern void espeak_SetSynthCallback(SynthCallback callback);

    [DllImport("espeak-ng", EntryPoint = "espeak_SetVoiceByName", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_SetVoiceByName(IntPtr name);

    [DllImport("espeak-ng", EntryPoint = "espeak_SetVoiceByProperties", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_SetVoiceByProperties(ref EspeakVoice voice);

    [DllImport("espeak-ng", EntryPoint = "espeak_SetParameter", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_SetParameter(int parameter, int value, int relative);

    [DllImport("espeak-ng", EntryPoint = "espeak_Synth", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_Synth(IntPtr text, UIntPtr size, uint position, int positionType,
        uint endPosition, uint flags, IntPtr uniqueIdentifier, IntPtr userData);

    [DllImport("espeak-ng", EntryPoint = "espeak_Synchronize", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_Synchronize();

    [DllImport("espeak-ng", EntryPoint = "espeak_Cancel", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_Cancel();

    [DllImport("espeak-ng", EntryPoint = "espeak_Terminate", CallingConvention = CallingConvention.Cdecl)]
    private static extern int espeak_Terminate();

    // Rooted for the lifetime of the process so the native engine never calls a collected delegate.
    private static readonly SynthCallback Callback = OnSynthCallback;
    private static readonly List<short> Samples = new List<short>(131072);

    private static bool _initialized;
    private static int _sampleRate = 22050;

    public static bool IsInitialized => _initialized;

    public static bool Initialize(string dataParentPath, float speechRate)
    {
        if (_initialized)
        {
            ApplyRate(speechRate);
            return true;
        }

        if (string.IsNullOrEmpty(dataParentPath)) return false;

        IntPtr pathPtr = AllocUtf8(dataParentPath, out _);
        try
        {
            int rate = espeak_Initialize(AudioOutputSynchronous, 0, pathPtr, InitializeDontExit);
            if (rate <= 0) return false;
            _sampleRate = rate;
        }
        finally
        {
            Marshal.FreeHGlobal(pathPtr);
        }

        espeak_SetSynthCallback(Callback);
        SelectEnglishVoice();
        ApplyRate(speechRate);
        _initialized = true;
        return true;
    }

    public static AudioClip Synthesize(string text, float speechRate)
    {
        if (!_initialized || string.IsNullOrWhiteSpace(text)) return null;

        ApplyRate(speechRate);
        Samples.Clear();

        IntPtr textPtr = AllocUtf8(text, out int byteLength);
        try
        {
            int result = espeak_Synth(textPtr, (UIntPtr)(ulong)byteLength, 0, PositionCharacter,
                0, CharsUtf8, IntPtr.Zero, IntPtr.Zero);
            if (result != 0) return null;
            espeak_Synchronize();
        }
        finally
        {
            Marshal.FreeHGlobal(textPtr);
        }

        int sampleCount = Samples.Count;
        if (sampleCount <= 0) return null;

        float[] data = new float[sampleCount];
        for (int i = 0; i < sampleCount; i++)
            data[i] = Samples[i] / 32768f;
        Samples.Clear();

        AudioClip clip = AudioClip.Create("GuidedSpeechClip", sampleCount, 1, Mathf.Max(8000, _sampleRate), false);
        clip.SetData(data, 0);
        return clip;
    }

    public static void Cancel()
    {
        if (!_initialized) return;
        try { espeak_Cancel(); }
        catch { }
    }

    public static void Shutdown()
    {
        if (!_initialized) return;
        _initialized = false;
        try { espeak_Terminate(); }
        catch { }
        Samples.Clear();
    }

    private static void ApplyRate(float speechRate)
    {
        int rate = Mathf.Clamp(Mathf.RoundToInt(175f * Mathf.Clamp(speechRate, 0.6f, 1.6f)), 80, 450);
        espeak_SetParameter(ParameterRate, rate, 0);
    }

    private static void SelectEnglishVoice()
    {
        if (TrySetLanguage("en-us")) return;
        if (TrySetLanguage("en")) return;

        IntPtr namePtr = AllocUtf8("en-us", out _);
        try { espeak_SetVoiceByName(namePtr); }
        finally { Marshal.FreeHGlobal(namePtr); }
    }

    private static bool TrySetLanguage(string language)
    {
        IntPtr languagePtr = AllocUtf8(language, out _);
        try
        {
            var voice = new EspeakVoice { languages = languagePtr };
            return espeak_SetVoiceByProperties(ref voice) == 0;
        }
        finally
        {
            Marshal.FreeHGlobal(languagePtr);
        }
    }

    private static int OnSynthCallback(IntPtr wav, int numsamples, IntPtr events)
    {
        if (numsamples <= 0 || wav == IntPtr.Zero) return 0;

        short[] chunk = new short[numsamples];
        Marshal.Copy(wav, chunk, 0, numsamples);
        Samples.AddRange(chunk);
        return 0;
    }

    private static IntPtr AllocUtf8(string value, out int byteLength)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
        byteLength = bytes.Length + 1;
        IntPtr ptr = Marshal.AllocHGlobal(byteLength);
        if (bytes.Length > 0) Marshal.Copy(bytes, 0, ptr, bytes.Length);
        Marshal.WriteByte(ptr, bytes.Length, 0);
        return ptr;
    }
}
