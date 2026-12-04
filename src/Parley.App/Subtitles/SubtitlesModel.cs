using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace Parley.App.Subtitles;

/// Реплика в окне субтитров. Крупно — перевод (пока его нет — оригинал, бледно), мелко — оригинал.
public sealed class SubtitleLine(int id, string original, DateTime time) : INotifyPropertyChanged
{
    public int Id { get; } = id;
    public string Original { get; } = original;
    public DateTime Time { get; } = time;

    private string? _translation;
    private bool _sameLanguage, _failed;

    public string? Translation
    {
        get => _translation;
        set { _translation = value; Changed(); Changed(nameof(MainText)); Changed(nameof(SubText)); Changed(nameof(SubVisibility)); Changed(nameof(MainOpacity)); }
    }

    /// Реплика уже на языке субтитров: показываем как есть, без строки оригинала.
    public bool SameLanguage
    {
        get => _sameLanguage;
        set { _sameLanguage = value; Changed(); Changed(nameof(SubVisibility)); Changed(nameof(MainOpacity)); }
    }

    public bool Failed
    {
        get => _failed;
        set { _failed = value; Changed(); Changed(nameof(SubText)); Changed(nameof(SubVisibility)); Changed(nameof(MainOpacity)); }
    }

    public string MainText => Translation ?? Original;
    public string SubText => Failed ? "Перевод не удался" : Original;
    public Visibility SubVisibility => SameLanguage || (Translation is null && !Failed) ? Visibility.Collapsed : Visibility.Visible;
    public double MainOpacity => Translation is null && !SameLanguage && !Failed ? 0.55 : 1.0;
    public string TimeText => Time.ToString("HH:mm:ss");

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

/// Состояние окна субтитров. Менять только в потоке интерфейса.
public sealed class SubtitlesModel : INotifyPropertyChanged
{
    private const int Keep = 60;
    private string _status = "";

    public ObservableCollection<SubtitleLine> Lines { get; } = [];

    /// Строка состояния: «Слушаю звонок…», «Скачиваю модель… 42%», текст ошибки.
    public string Status
    {
        get => _status;
        set { _status = value; PropertyChanged?.Invoke(this, new(nameof(Status))); }
    }

    public void Add(SubtitleLine line)
    {
        Lines.Add(line);
        while (Lines.Count > Keep) Lines.RemoveAt(0);
    }

    /// Последние реплики для контекста перевода (новая ещё не добавлена).
    public IReadOnlyList<string> RecentOriginals(int count = 3) =>
        Lines.Skip(Math.Max(0, Lines.Count - count)).Select(l => l.Original).ToList();

    public void Clear() => Lines.Clear();

    public event PropertyChangedEventHandler? PropertyChanged;
}
