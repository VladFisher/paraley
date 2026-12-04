using System.Text.Json;

namespace Parley.Core;

/// История звонков: по файлу на звонок в %LOCALAPPDATA%\Parley\Calls (папка профиля доступна только владельцу).
public sealed class CallStore(string directory)
{
    private readonly Lock _gate = new();
    private List<CallRecord>? _calls;

    public event Action? Changed;

    /// Все звонки, новые сверху.
    public IReadOnlyList<CallRecord> All()
    {
        lock (_gate) return Load().OrderByDescending(c => c.Started).ToList();
    }

    public CallRecord? Get(Guid id)
    {
        lock (_gate) return Load().FirstOrDefault(c => c.Id == id);
    }

    public void Save(CallRecord call)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(directory);
            var path = PathOf(call);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(call, AppSettings.Json));
            File.Move(temp, path, overwrite: true);
            var calls = Load();
            calls.RemoveAll(c => c.Id == call.Id);
            calls.Add(call);
        }
        Changed?.Invoke();
    }

    public void Delete(Guid id)
    {
        lock (_gate)
        {
            var calls = Load();
            foreach (var call in calls.Where(c => c.Id == id).ToList())
            {
                File.Delete(PathOf(call));
                calls.Remove(call);
            }
        }
        Changed?.Invoke();
    }

    public void DeleteAll()
    {
        lock (_gate)
        {
            foreach (var call in Load()) File.Delete(PathOf(call));
            _calls = [];
        }
        Changed?.Invoke();
    }

    /// Поиск по репликам (оригинал и перевод), участникам и выжимке, без учёта регистра.
    public static bool Matches(CallRecord call, string query)
    {
        query = query.Trim();
        if (query.Length == 0) return true;
        bool Has(string? text) => text?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true;
        return call.Participants.Any(Has) || Has(call.Summary)
            || call.Lines.Any(l => Has(l.Original) || Has(l.Translation));
    }

    private string PathOf(CallRecord call) => Path.Combine(directory, $"{call.Started:yyyyMMdd-HHmmss}-{call.Id:N}.json");

    private List<CallRecord> Load()
    {
        if (_calls is not null) return _calls;
        _calls = [];
        if (!Directory.Exists(directory)) return _calls;
        foreach (var file in Directory.GetFiles(directory, "*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<CallRecord>(File.ReadAllText(file), AppSettings.Json) is { } call) _calls.Add(call);
            }
            catch (Exception error) when (error is JsonException or IOException)
            {
                Log.Write($"calls: {Path.GetFileName(file)} unreadable ({error.GetType().Name})");
            }
        }
        return _calls;
    }
}
