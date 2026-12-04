using System.Text.Json;

namespace Parley.Core;

/// Голос, который вы назвали: имя и отпечаток (256 чисел — не запись голоса).
public sealed record KnownVoice(Guid Id, string Name, float[] Embedding, DateTimeOffset Updated);

/// Запомненные голоса: в следующих звонках собеседник сразу подписан своим именем.
/// Хранятся только на этом компьютере, в voices.json (папка профиля доступна только владельцу).
public sealed class VoiceBook(string path)
{
    private readonly Lock _gate = new();
    private List<KnownVoice> _voices = Load(path);

    public event Action? Changed;

    public IReadOnlyList<KnownVoice> Voices
    {
        get { lock (_gate) return _voices.ToList(); }
    }

    /// Новый голос или обновлённый (имя и свежий отпечаток). Возвращает его Id.
    public Guid Upsert(Guid? id, string name, float[] embedding)
    {
        Guid result;
        lock (_gate)
        {
            var index = id is null ? -1 : _voices.FindIndex(v => v.Id == id);
            var voice = new KnownVoice(index >= 0 ? id!.Value : Guid.NewGuid(), name, embedding, DateTimeOffset.Now);
            if (index >= 0) _voices[index] = voice; else _voices.Add(voice);
            result = voice.Id;
            Save();
        }
        Log.Write("speakers: voice remembered");
        Changed?.Invoke();
        return result;
    }

    public void Delete(Guid id)
    {
        lock (_gate) { _voices.RemoveAll(v => v.Id == id); Save(); }
        Changed?.Invoke();
    }

    public void DeleteAll()
    {
        lock (_gate) { _voices = []; Save(); }
        Changed?.Invoke();
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_voices, AppSettings.Json));
        File.Move(temp, path, overwrite: true);
    }

    private static List<KnownVoice> Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<KnownVoice>>(File.ReadAllText(path), AppSettings.Json) ?? [] : [];
        }
        catch (Exception error) when (error is JsonException or IOException)
        {
            Log.Write($"speakers: voices.json unreadable ({error.GetType().Name})");
            return [];
        }
    }
}
