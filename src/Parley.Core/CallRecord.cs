using System.Text;

namespace Parley.Core;

/// Реплика звонка. Speaker == null у ваших реплик (Mine) и когда голос не распознан.
public sealed record CallLine(DateTimeOffset Time, int? Speaker, bool Mine, string Original, string? Translation);

/// Сохранённый звонок: расшифровка, имена собеседников и выжимка.
public sealed class CallRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset Started { get; init; }
    public TimeSpan Duration { get; set; }
    public List<CallLine> Lines { get; init; } = [];
    public Dictionary<int, string> Names { get; init; } = [];
    public string? Summary { get; set; }
    public DateTimeOffset? SummaryDate { get; set; }
    public string? SummaryModel { get; set; }

    public string SpeakerName(CallLine line) =>
        line.Mine ? "Вы"
        : line.Speaker is { } speaker ? Names.GetValueOrDefault(speaker) ?? $"Собеседник {speaker}"
        : "Собеседник";

    /// Собеседники в порядке первой реплики, без вас.
    public IReadOnlyList<string> Participants =>
        Lines.Where(l => !l.Mine && l.Speaker is not null)
             .Select(l => l.Speaker!.Value)
             .Distinct()
             .Select(s => Names.GetValueOrDefault(s) ?? $"Собеседник {s}")
             .ToList();

    public string Transcript(bool withTranslation)
    {
        var text = new StringBuilder();
        foreach (var line in Lines)
        {
            text.Append($"[{line.Time:HH:mm:ss}] {SpeakerName(line)}: {line.Original}");
            if (withTranslation && !string.IsNullOrWhiteSpace(line.Translation))
                text.Append($"\n    → {line.Translation}");
            text.Append('\n');
        }
        return text.ToString().TrimEnd();
    }
}
