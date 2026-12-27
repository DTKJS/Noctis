using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Microsoft.Win32;
using Noctis.Core.Settings;

namespace Noctis.Services;

/// <summary>
/// Manages an on-demand local Ollama server (`ollama.exe serve`) tied to Noctis's lifetime:
/// - Automatically starts Ollama silently in the background when Noctis opens (if a local Ollama provider is configured)
///   or right before a local Ollama translation/test runs.
/// - Never spawns duplicates if Ollama is already running.
/// - On full Noctis exit, cleanly terminates ONLY the `ollama serve` process started by Noctis (freeing GPU VRAM),
///   leaving any user-launched Ollama instance untouched.
/// </summary>
public sealed class OllamaService : IDisposable
{
    private const int DefaultOllamaPort = 11434;

    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly object _procSync = new();
    private readonly HttpClient _probeHttp;
    private Process? _ownedProcess;
    private bool _disposed;

    public OllamaService()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromMilliseconds(700)
        };
        _probeHttp = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMilliseconds(900)
        };
    }

    public static bool IsOllamaUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
            return false;
        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri))
            return false;
        return uri.IsLoopback && uri.Port == DefaultOllamaPort;
    }

    public static bool HasLocalOllamaProvider(AppSettings settings)
    {
        return settings.LlmProviders.Any(p => IsOllamaUrl(p.BaseUrl));
    }

    public static string? GetFirstOllamaBaseUrl(AppSettings settings)
    {
        return settings.LlmProviders.FirstOrDefault(p => IsOllamaUrl(p.BaseUrl))?.BaseUrl;
    }

    public static string? GetOllamaBaseUrlForEngine(AppSettings settings, string engineId)
    {
        var provider = settings.LlmProviders.FirstOrDefault(
            p => string.Equals(p.Id, engineId, StringComparison.Ordinal));
        return provider is not null && IsOllamaUrl(provider.BaseUrl) ? provider.BaseUrl : null;
    }

    /// <summary>
    /// Ensures a local Ollama HTTP server is reachable. If not running, launches `ollama.exe serve`
    /// silently in the background and waits until `/api/version` responds (up to ~8 seconds).
    /// </summary>
    public async Task<bool> EnsureRunningAsync(string? baseUrl, CancellationToken cancellationToken = default)
    {
        if (_disposed)
            return false;

        string probeUrl = BuildProbeUrl(baseUrl);
        if (await IsAliveAsync(probeUrl, cancellationToken).ConfigureAwait(false))
            return true;

        await _startLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
                return false;

            if (await IsAliveAsync(probeUrl, cancellationToken).ConfigureAwait(false))
                return true;

            Process? existingOwned;
            lock (_procSync)
            {
                existingOwned = _ownedProcess;
                if (existingOwned is { HasExited: true })
                {
                    existingOwned.Dispose();
                    _ownedProcess = null;
                    existingOwned = null;
                }
            }

            if (existingOwned is null)
            {
                string? exePath = FindOllamaExecutable();
                if (string.IsNullOrEmpty(exePath))
                    return false;

                var proc = StartHiddenServer(exePath);
                if (proc is null)
                    return false;

                lock (_procSync)
                {
                    if (_disposed)
                    {
                        TryKillTree(proc);
                        proc.Dispose();
                        return false;
                    }
                    _ownedProcess = proc;
                }
            }

            // Wait up to 8 seconds for Ollama to bind 127.0.0.1:11434
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !cancellationToken.IsCancellationRequested && !_disposed)
            {
                if (await IsAliveAsync(probeUrl, cancellationToken).ConfigureAwait(false))
                    return true;

                lock (_procSync)
                {
                    if (_ownedProcess is { HasExited: true })
                        return false;
                }

                await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            }

            return await IsAliveAsync(probeUrl, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _startLock.Release();
        }
    }

    private async Task<bool> IsAliveAsync(string probeUrl, CancellationToken cancellationToken)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMilliseconds(800));
            using var resp = await _probeHttp.GetAsync(probeUrl, cts.Token).ConfigureAwait(false);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static string BuildProbeUrl(string? baseUrl)
    {
        int port = DefaultOllamaPort;
        if (!string.IsNullOrWhiteSpace(baseUrl) && Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) && uri.Port > 0)
            port = uri.Port;
        return $"http://127.0.0.1:{port}/api/version";
    }

    private static Process? StartHiddenServer(string exePath)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "serve",
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = false,
                RedirectStandardError = false
            };

            // Pick up fresh user/machine OLLAMA_* env vars (e.g. OLLAMA_MODELS on a non-C: drive)
            // even if Explorer has not refreshed its environment block since installation.
            EnsureEnvVar(psi, "OLLAMA_MODELS");
            EnsureEnvVar(psi, "OLLAMA_HOST");
            EnsureEnvVar(psi, "OLLAMA_KEEP_ALIVE");

            return Process.Start(psi);
        }
        catch
        {
            return null;
        }
    }

    private static void EnsureEnvVar(ProcessStartInfo psi, string name)
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))
            return;

        string? value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        if (string.IsNullOrWhiteSpace(value))
            value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);

        if (!string.IsNullOrWhiteSpace(value))
            psi.Environment[name] = value;
    }

    public static string? FindOllamaExecutable()
    {
        // 1. Search Process, User, and Machine PATH entries
        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            string? pathEnv = Environment.GetEnvironmentVariable("PATH", target);
            if (string.IsNullOrWhiteSpace(pathEnv))
                continue;

            foreach (string rawDir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string dir = rawDir.Trim('"');
                if (string.IsNullOrWhiteSpace(dir) || !seenDirs.Add(dir))
                    continue;

                string candidate = Path.Combine(dir, "ollama.exe");
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        // 2. Check Windows Uninstall registry keys (handles custom install directories)
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            string? fromReg = FindInUninstallRegistry(root);
            if (!string.IsNullOrEmpty(fromReg))
                return fromReg;
        }

        // 3. Standard fallback locations
        string[] fallbacks =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ollama", "ollama.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Ollama", "ollama.exe")
        ];

        foreach (string path in fallbacks)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                return path;
        }

        return null;
    }

    private static string? FindInUninstallRegistry(RegistryKey root)
    {
        try
        {
            using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null)
                return null;

            foreach (string subName in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var sub = uninstall.OpenSubKey(subName);
                    string? displayName = sub?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(displayName) ||
                        !displayName.Contains("Ollama", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string? installLoc = sub?.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrWhiteSpace(installLoc))
                    {
                        string candidate = Path.Combine(installLoc.Trim('"'), "ollama.exe");
                        if (File.Exists(candidate))
                            return candidate;
                    }
                }
                catch
                {
                    // Ignore inaccessible registry entries
                }
            }
        }
        catch
        {
            // Ignore registry access failures
        }
        return null;
    }

    private static void TryKillTree(Process proc)
    {
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(1500);
            }
        }
        catch
        {
            // Best-effort cleanup on exit
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        Process? procToStop;
        lock (_procSync)
        {
            procToStop = _ownedProcess;
            _ownedProcess = null;
        }

        if (procToStop is not null)
        {
            TryKillTree(procToStop);
            procToStop.Dispose();
        }

        _probeHttp.Dispose();
        _startLock.Dispose();
    }
}
