using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Parley.App.Subtitles;

/// Реплика в окне субтитров. Крупно — перевод (пока его нет — оригинал, бледно), мелко — оригинал.
/// Над строкой, где сменился говорящий, — подпись «Собеседник N» (или имя) своим цветом; щелчок — переименовать.
public sealed class SubtitleLine(SubtitlesModel owner, int id, string original, int? speaker, DateTime time) : INotifyPropertyChanged
{
    public int Id { get; } = id;
    public string Original { get; } = original;
    /// Номер собеседника в звонке (с 1); null — голос не узнан.
    public int? Speaker { get; } = speaker;
    public DateTime Time { get; } = time;

    private string? _translation;
    private bool _sameLanguage, _failed, _showLabel, _editing;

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

    // ---- подпись говорящего ----
    public string LabelText => Speaker is { } s ? owner.NameOf(s) : "";
    public SolidColorBrush LabelBrush => new(SpeakerColors.Of(Speaker ?? 0));
    public Visibility LabelVisibility => _showLabel && !_editing ? Visibility.Visible : Visibility.Collapsed;
    public bool IsEditing => _editing;
    public string TimeText => Time.ToString("HH:mm:ss");

    internal void SetLabel(bool show)
    {
        if (_showLabel == show) { Changed(nameof(LabelText)); return; }
        _showLabel = show;
        Changed(nameof(LabelVisibility));
        Changed(nameof(LabelText));
    }

    public void OnLabelTapped(object sender, TappedRoutedEventArgs e)
    {
        if (Speaker is not > 0) return; // «Вы» не переименовываются
        _editing = true;
        owner.RequestEditing();
        Changed(nameof(IsEditing));
        Changed(nameof(LabelVisibility));
    }

    public void OnEditorLoaded(object sender, RoutedEventArgs e)
    {
        var box = (TextBox)sender;
        box.Text = owner.CustomName(Speaker ?? 0) ?? "";
        box.PlaceholderText = $"Собеседник {Speaker}";
        box.Focus(FocusState.Programmatic);
        box.SelectAll();
    }

    public void OnEditorKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; FinishEditing(((TextBox)sender).Text); }
        else if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; FinishEditing(null); }
    }

    public void OnEditorLostFocus(object sender, RoutedEventArgs e)
    {
        if (_editing) FinishEditing(((TextBox)sender).Text);
    }

    /// null — отмена; пустая строка возвращает номер.
    private void FinishEditing(string? name)
    {
        if (!_editing) return;
        _editing = false;
        Changed(nameof(IsEditing));
        Changed(nameof(LabelVisibility));
        if (name is not null && Speaker is { } s) owner.Rename(s, name);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

/// Цвета собеседников — как в макетах; 0 — «Вы».
public static class SpeakerColors
{
    private static readonly Windows.UI.Color[] Palette =
    [
        Windows.UI.Color.FromArgb(255, 0xFF, 0xB3, 0x5C),
        Windows.UI.Color.FromArgb(255, 0x7F, 0xD3, 0xFF),
        Windows.UI.Color.FromArgb(255, 0xB7, 0xE0, 0x7A),
        Windows.UI.Color.FromArgb(255, 0xFF, 0x8F, 0xA3),
        Windows.UI.Color.FromArgb(255, 0xFF, 0xD9, 0x5C),
        Windows.UI.Color.FromArgb(255, 0x8F, 0xE3, 0xD0),
    ];

    public static Windows.UI.Color Of(int speaker) =>
        speaker <= 0 ? Windows.UI.Color.FromArgb(255, 0xC9, 0xB3, 0xFF) : Palette[(speaker - 1) % Palette.Length];
}

/// Состояние окна субтитров. Менять только в потоке интерфейса.
public sealed class SubtitlesModel : INotifyPropertyChanged
{
    private const int Keep = 60;
    private string _status = "";
    private bool _recording, _speaking;
    private readonly Dictionary<int, string> _names = [];

    public ObservableCollection<SubtitleLine> Lines { get; } = [];
    /// Весь звонок (в окне — только последние строки): из него сохраняется расшифровка.
    public List<SubtitleLine> History { get; } = [];

    /// Вы назвали собеседника (имя уже без пробелов по краям; пустое — вернули номер).
    public event Action<int, string>? Renamed;
    /// Начали переименовывать — окну нужен фокус клавиатуры.
    public event Action? EditingRequested;

    /// Строка состояния: «Слушаю звонок…», «Скачиваю модель… 42%», текст ошибки.
    public string Status
    {
        get => _status;
        set { _status = value; Changed(nameof(Status)); Changed(nameof(DisplayStatus)); }
    }

    /// Пока держат клавишу «говорю» — подсказка вместо состояния.
    public string DisplayStatus => _recording ? "Говорите… отпустите клавишу — перевод прозвучит собеседнику" : _status;

    public bool Recording
    {
        get => _recording;
        set { _recording = value; Changed(nameof(DisplayStatus)); Changed(nameof(DotBrush)); }
    }

    /// Звучит или стоит в очереди озвучка вашей речи — видна кнопка «Стоп».
    public bool Speaking
    {
        get => _speaking;
        set { _speaking = value; Changed(nameof(StopVisibility)); }
    }

    public Visibility StopVisibility => _speaking ? Visibility.Visible : Visibility.Collapsed;

    public SolidColorBrush DotBrush => new(_recording
        ? Windows.UI.Color.FromArgb(255, 0xC9, 0xB3, 0xFF)
        : Windows.UI.Color.FromArgb(255, 0x6C, 0xCB, 0x5F));

    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));

    public SubtitleLine CreateLine(int id, string original, int? speaker) => new(this, id, original, speaker, DateTime.Now);

    public void Add(SubtitleLine line)
    {
        Lines.Add(line);
        History.Add(line);
        while (Lines.Count > Keep) Lines.RemoveAt(0);
        UpdateLabels();
    }

    /// Подписи показываем, когда в звонке больше одного голоса, — над строкой, где сменился говорящий.
    private void UpdateLabels()
    {
        var many = Lines.Select(l => l.Speaker).OfType<int>().Distinct().Count() > 1;
        int? previous = null;
        for (var i = 0; i < Lines.Count; i++)
        {
            var line = Lines[i];
            line.SetLabel(many && line.Speaker is not null && (i == 0 || line.Speaker != previous));
            previous = line.Speaker;
        }
    }

    /// 0 — «Вы», иначе имя или «Собеседник N».
    public string NameOf(int speaker) => speaker == 0 ? "Вы" : _names.GetValueOrDefault(speaker) ?? $"Собеседник {speaker}";

    public string? CustomName(int speaker) => _names.GetValueOrDefault(speaker);

    public IReadOnlyDictionary<int, string> Names => _names;

    /// Имя от запомненного голоса — без события переименования.
    public void SetKnownName(int speaker, string name)
    {
        if (_names.ContainsKey(speaker)) return;
        _names[speaker] = name;
    }

    public void Rename(int speaker, string name)
    {
        name = name.Trim();
        if (name.Length > 40) name = name[..40];
        if (name.Length == 0) _names.Remove(speaker); else _names[speaker] = name;
        UpdateLabels();
        Renamed?.Invoke(speaker, name);
    }

    internal void RequestEditing() => EditingRequested?.Invoke();

    /// Последние реплики для контекста перевода (новая ещё не добавлена); при нескольких голосах — с подписью.
    public IReadOnlyList<string> RecentOriginals(int count = 3)
    {
        var many = Lines.Select(l => l.Speaker).OfType<int>().Distinct().Count() > 1;
        return Lines.Skip(Math.Max(0, Lines.Count - count))
            .Select(l => l.Speaker == 0 ? $"Я: {l.Original}" : many && l.Speaker is { } s ? $"{NameOf(s)}: {l.Original}" : l.Original)
            .ToList();
    }

    public void Clear()
    {
        Lines.Clear();
        History.Clear();
        _names.Clear();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
