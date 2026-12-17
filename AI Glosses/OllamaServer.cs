using System.Diagnostics;
using System.Text.Json;

namespace AI_Glosses;

/// <summary>
/// Starts Ollama ("ollama serve") with the settings it needs to use the GPU (OLLAMA_VULKAN,
/// OLLAMA_IGPU_ENABLE), and restarts it when it stops answering. An Ollama that is already running
/// (e.g. the tray app, started without those settings, so on the CPU) is stopped first, so the
/// settings always apply. Ollama's own output goes to a log file next to the answer cache.
/// </summary>
public sealed class OllamaServer(OllamaSettings settings, string logPath) : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private Process? _process;
    private StreamWriter? _log;

    /// <summary>Makes sure our own Ollama is running with the settings; true if it answers.</summary>
    public async Task<bool> StartAsync(CancellationToken cancel)
    {
        if (_process is { HasExited: false } && await IsUpAsync()) return true;
        StopOthers();
        Start();
        return await WaitUntilUpAsync(cancel);
    }

    /// <summary>Stops Ollama (ours and any other) and starts it again.</summary>
    public async Task<bool> RestartAsync(CancellationToken cancel)
    {
        StopOurs();
        StopOthers();
        await Task.Delay(TimeSpan.FromSeconds(2), cancel);
        Start();
        return await WaitUntilUpAsync(cancel);
    }

    /// <summary>
    /// True if the model is on the GPU (some of it in video memory), false if on the CPU only,
    /// null if no model is loaded yet or Ollama doesn't say.
    /// </summary>
    public async Task<bool?> ModelOnGpuAsync()
    {
        try
        {
            using var doc = JsonDocument.Parse(await _http.GetStringAsync($"{settings.Url}/api/ps"));
            foreach (var model in doc.RootElement.GetProperty("models").EnumerateArray())
            {
                if (model.TryGetProperty("size_vram", out var vram)) return vram.GetInt64() > 0;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
        }
        return null;
    }

    private void Start()
    {
        var info = new ProcessStartInfo(settings.OllamaPath, "serve")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var (name, value) in settings.ServerEnvironment) info.Environment[name] = value;
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        _log ??= new StreamWriter(logPath, append: true) { AutoFlush = true };
        _log.WriteLine($"--- {DateTime.Now:yyyy-MM-dd HH:mm:ss} starting: {settings.OllamaPath} serve " +
                       string.Join(" ", settings.ServerEnvironment.Select(p => $"{p.Key}={p.Value}")));
        _process = Process.Start(info) ?? throw new InvalidOperationException($"Couldn't start {settings.OllamaPath}");
        _process.OutputDataReceived += (_, e) => { if (e.Data is not null) Log(e.Data); };
        _process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Log(e.Data); };
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        Console.WriteLine($"Started Ollama with {string.Join(", ", settings.ServerEnvironment.Keys)} (log: {logPath}).");
    }

    private void Log(string line)
    {
        lock (this) _log?.WriteLine(line);
    }

    private async Task<bool> WaitUntilUpAsync(CancellationToken cancel)
    {
        for (var waited = 0; waited < 60; waited++)
        {
            if (await IsUpAsync()) return true;
            if (_process is { HasExited: true }) return false;
            await Task.Delay(TimeSpan.FromSeconds(1), cancel);
        }
        return false;
    }

    private async Task<bool> IsUpAsync()
    {
        try
        {
            using var response = await _http.GetAsync($"{settings.Url}/api/version");
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private void StopOurs()
    {
        if (_process is null) return;
        try
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            _process.WaitForExit(10_000);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        _process.Dispose();
        _process = null;
    }

    /// <summary>Stops any other Ollama: the tray app ("ollama app") first, or it would start its own server again.</summary>
    private static void StopOthers()
    {
        foreach (var name in new[] { "ollama app", "ollama" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(10_000);
                    Console.WriteLine($"Stopped the running {name} (it was started without the GPU settings).");
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
    }

    /// <summary>Leaves Ollama running (it keeps the model loaded for the next run); only closes the log.</summary>
    public void Dispose()
    {
        _http.Dispose();
        _log?.Dispose();
    }
}
