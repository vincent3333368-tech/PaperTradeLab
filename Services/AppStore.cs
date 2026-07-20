using System.Text.Json;
using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class AppStore
{
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public AppState State { get; private set; }

    public AppStore(IWebHostEnvironment env)
    {
        var dataDir = Path.Combine(env.ContentRootPath, "data");
        Directory.CreateDirectory(dataDir);
        _path = Path.Combine(dataDir, "papertrade.json");
        State = File.Exists(_path)
            ? JsonSerializer.Deserialize<AppState>(File.ReadAllText(_path), _json) ?? new AppState()
            : new AppState();
        var demoAdmin = State.Users.FirstOrDefault(x => x.Email.Equals("demo@papertrade.local", StringComparison.OrdinalIgnoreCase));
        if (demoAdmin is not null) demoAdmin.IsAdmin = true;
    }

    public async Task<T> WriteAsync<T>(Func<AppState, T> action)
    {
        await _gate.WaitAsync();
        try
        {
            var result = action(State);
            var temp = _path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(State, _json));
            File.Move(temp, _path, true);
            return result;
        }
        finally { _gate.Release(); }
    }
}
