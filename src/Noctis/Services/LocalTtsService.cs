using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Noctis.Core.Text;
using SherpaOnnx;

namespace Noctis.Services;

public sealed record TtsStatusInfo(
    bool Available,
    string ResolvedModelPath,
    string ModelLabel,
    string Message);

/// <summary>
/// Pure-offline CPU text-to-speech service powered by sherpa-onnx + MeloTTS (vits-melo-tts-zh_en).
/// - Runs strictly on CPU (0 GPU VRAM usage) so it never competes with local Ollama LLMs.
/// - Lazy-loaded on first playback and kept warm in RAM for sub-300ms subsequent sentences.
/// - Synthesizes sentence-by-sentence into compact 16-bit PCM WAV chunks for gapless Web Audio streaming.
/// </summary>
public sealed class LocalTtsService : IDisposable
{
    private const string DefaultModelFolderName = "vits-melo-tts-zh_en";

    private readonly SemaphoreSlim _engineLock = new(1, 1);
    private static int _nativePreloaded;
    private OfflineTts? _tts;
    private string _loadedModelDir = string.Empty;
    private bool _disposed;

    public static string? ResolveModelDirectory(string? configuredPath)
    {
        foreach (string candidate in EnumerateCandidates(configuredPath))
        {
            if (IsValidMeloDirectory(candidate))
                return candidate;
        }
        return null;
    }

    public static bool IsValidMeloDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return false;

        return File.Exists(Path.Combine(dir, "model.onnx"))
            && File.Exists(Path.Combine(dir, "tokens.txt"))
            && File.Exists(Path.Combine(dir, "lexicon.txt"));
    }

    public TtsStatusInfo GetStatus(string? configuredPath)
    {
        string? resolved = ResolveModelDirectory(configuredPath);
        if (!string.IsNullOrEmpty(resolved))
        {
            return new TtsStatusInfo(
                true,
                resolved,
                "MeloTTS (中英混读 · 纯离线 CPU)",
                $"已就绪（0 显存占用）：{resolved}");
        }

        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return new TtsStatusInfo(
                false,
                string.Empty,
                "未检测到有效模型",
                "所选目录未找到 model.onnx / tokens.txt / lexicon.txt，将自动回退系统离线语音。");
        }

        return new TtsStatusInfo(
            false,
            string.Empty,
            "未安装 MeloTTS 模型",
            "未检测到本地 MeloTTS 模型目录（vits-melo-tts-zh_en），将自动使用系统自带离线语音。");
    }

    public async Task<bool> SynthesizeStreamingAsync(
        string text,
        string? configuredModelPath,
        double speed,
        Func<int, int, TtsChunk, string, int, Task> onChunkReady,
        CancellationToken cancellationToken,
        bool skipBrackets = false)
    {
        var chunks = TtsTextSplitter.SplitWithSpans(text, skipBrackets);
        if (chunks.Count == 0)
            return true;

        float safeSpeed = (float)Math.Clamp(speed, 0.7, 1.5);

        await _engineLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
                return false;

            string? modelDir = ResolveModelDirectory(configuredModelPath);
            if (string.IsNullOrEmpty(modelDir))
                return false;

            EnsureModelLoadedLocked(modelDir);
            if (_tts is null)
                return false;

            for (int i = 0; i < chunks.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var chunk = chunks[i];
                var audio = _tts.Generate(chunk.SpeakText, safeSpeed, speakerId: 0);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (audio?.Samples is { Length: > 0 } samples)
                    {
                        byte[] wavBytes = EncodePcm16Wav(samples, audio.SampleRate);
                        string base64 = Convert.ToBase64String(wavBytes);
                        await onChunkReady(i, chunks.Count, chunk, base64, audio.SampleRate).ConfigureAwait(false);
                    }
                }
                finally
                {
                    audio?.Dispose();
                }
            }

            return true;
        }
        finally
        {
            _engineLock.Release();
        }
    }

    private void EnsureModelLoadedLocked(string modelDir)
    {
        if (_tts is not null && string.Equals(_loadedModelDir, modelDir, StringComparison.OrdinalIgnoreCase))
            return;

        _tts?.Dispose();
        _tts = null;
        _loadedModelDir = string.Empty;

        EnsureNativeLibrariesPreloaded();

        var config = new OfflineTtsConfig();
        config.Model.Vits.Model = Path.Combine(modelDir, "model.onnx");
        config.Model.Vits.Tokens = Path.Combine(modelDir, "tokens.txt");
        config.Model.Vits.Lexicon = Path.Combine(modelDir, "lexicon.txt");

        string dictDir = Path.Combine(modelDir, "dict");
        if (Directory.Exists(dictDir))
            config.Model.Vits.DictDir = dictDir;

        config.Model.Vits.NoiseScale = 0.667f;
        config.Model.Vits.NoiseScaleW = 0.8f;
        config.Model.Vits.LengthScale = 1.0f;

        config.Model.Provider = "cpu";
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 4, 8);
        config.Model.Debug = 0;
        config.MaxNumSentences = 1;

        // Wire standard text-normalization FSTs (numbers, dates, phone numbers, heteronyms) when present
        string[] knownFsts = ["phone.fst", "date.fst", "number.fst", "new_heteronym.fst"];
        var foundFsts = knownFsts
            .Select(f => Path.Combine(modelDir, f))
            .Where(File.Exists)
            .ToArray();
        if (foundFsts.Length > 0)
            config.RuleFsts = string.Join(",", foundFsts);

        _tts = new OfflineTts(config);
        _loadedModelDir = modelDir;
    }

    /// <summary>
    /// Preloads our bundled onnxruntime.dll and sherpa-onnx-c-api.dll before SherpaOnnx P/Invokes.
    /// Prevents Windows 11's inbox C:\Windows\System32\onnxruntime.dll (v1.17.1) from shadowing
    /// our newer bundled ONNX Runtime (API v28) and causing an AccessViolationException.
    /// Supports both multi-file installs and PublishSingleFile self-extracted directories.
    /// </summary>
    private static void EnsureNativeLibrariesPreloaded()
    {
        if (Interlocked.CompareExchange(ref _nativePreloaded, 1, 0) != 0)
            return;

        var dirs = new List<string>();
        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string nativeSearchDirs)
        {
            foreach (string raw in nativeSearchDirs.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Directory.Exists(raw))
                    dirs.Add(raw);
            }
        }

        if (Directory.Exists(AppContext.BaseDirectory))
            dirs.Add(AppContext.BaseDirectory);

        string ridNative = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native");
        if (Directory.Exists(ridNative))
            dirs.Add(ridNative);

        TryPreloadFromDirs(dirs, "onnxruntime.dll");
        TryPreloadFromDirs(dirs, "sherpa-onnx-c-api.dll");
    }

    private static void TryPreloadFromDirs(IEnumerable<string> dirs, string dllName)
    {
        foreach (string dir in dirs)
        {
            string fullPath = Path.Combine(dir, dllName);
            if (File.Exists(fullPath) && NativeLibrary.TryLoad(fullPath, out _))
                return;
        }
    }

    public static byte[] EncodePcm16Wav(ReadOnlySpan<float> samples, int sampleRate)
    {
        int dataBytes = samples.Length * sizeof(short);
        byte[] wav = new byte[44 + dataBytes];
        Span<byte> span = wav;

        Encoding.ASCII.GetBytes("RIFF", span[0..4]);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..8], 36 + dataBytes);
        Encoding.ASCII.GetBytes("WAVE", span[8..12]);
        Encoding.ASCII.GetBytes("fmt ", span[12..16]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..20], 16); // PCM chunk size
        BinaryPrimitives.WriteInt16LittleEndian(span[20..22], 1);  // PCM format
        BinaryPrimitives.WriteInt16LittleEndian(span[22..24], 1);  // Mono
        BinaryPrimitives.WriteInt32LittleEndian(span[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..32], sampleRate * sizeof(short));
        BinaryPrimitives.WriteInt16LittleEndian(span[32..34], sizeof(short));
        BinaryPrimitives.WriteInt16LittleEndian(span[34..36], 16); // Bits per sample
        Encoding.ASCII.GetBytes("data", span[36..40]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..44], dataBytes);

        int offset = 44;
        for (int i = 0; i < samples.Length; i++)
        {
            float clamped = Math.Clamp(samples[i], -1.0f, 1.0f);
            short pcm = (short)Math.Round(clamped * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(offset, 2), pcm);
            offset += 2;
        }

        return wav;
    }

    private static IEnumerable<string> EnumerateCandidates(string? configuredPath)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        IEnumerable<string> Expand(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                yield break;

            string trimmed = raw.Trim().Trim('"');
            if (seen.Add(trimmed))
                yield return trimmed;

            string nested = Path.Combine(trimmed, DefaultModelFolderName);
            if (seen.Add(nested))
                yield return nested;
        }

        // 1. User-configured directory
        foreach (string p in Expand(configuredPath))
            yield return p;

        // 2. Environment variable (NOCTIS_TTS_MODEL)
        foreach (var target in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            foreach (string p in Expand(Environment.GetEnvironmentVariable("NOCTIS_TTS_MODEL", target)))
                yield return p;
        }

        // 3. Adjacent to executable & %LOCALAPPDATA%\Noctis\tts
        foreach (string p in Expand(Path.Combine(AppContext.BaseDirectory, "tts")))
            yield return p;

        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localApp))
        {
            foreach (string p in Expand(Path.Combine(localApp, "Noctis", "tts")))
                yield return p;
        }

        // 4. Conventional portable folder `<Drive>:\NoctisTTS` on any fixed drive
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch { yield break; }

        foreach (var drive in drives)
        {
            if (drive.DriveType != DriveType.Fixed)
                continue;
            string root;
            try { root = drive.RootDirectory.FullName; }
            catch { continue; }

            foreach (string p in Expand(Path.Combine(root, "NoctisTTS")))
                yield return p;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_engineLock.Wait(TimeSpan.FromSeconds(2)))
        {
            try
            {
                _tts?.Dispose();
                _tts = null;
            }
            finally
            {
                _engineLock.Release();
            }
        }
        else
        {
            _tts?.Dispose();
            _tts = null;
        }

        _engineLock.Dispose();
    }
}
