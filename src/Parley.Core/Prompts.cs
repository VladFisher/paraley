using System.Text.Json;

namespace Parley.Core;

/// Промпты из prompts.json (лежит рядом с приложением). Общие с Parakey — менять в обоих местах.
public sealed record Prompts(string Incoming, string Outgoing, string Summary, string SummaryNotes)
{
    public static Prompts Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var json = JsonDocument.Parse(stream);
        string Get(string name) => json.RootElement.GetProperty(name).GetString()
            ?? throw new InvalidDataException($"prompts.json: нет «{name}»");
        return new Prompts(Get("incoming"), Get("outgoing"), Get("summary"), Get("summaryNotes"));
    }

    public static Prompts LoadDefault() => Load(Path.Combine(AppContext.BaseDirectory, "prompts.json"));
}
