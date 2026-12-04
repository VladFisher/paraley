using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Parley.Core;

namespace Parley.App.Subtitles;

/// Окно субтитров: поверх всех окон, над панелью задач, без рамки заголовка, не в Alt+Tab.
/// Перетаскивается за строку состояния, размер меняется за край.
public sealed partial class SubtitlesWindow : Window
{
    public SubtitlesModel Model { get; }
    private readonly Action _stop;
    private bool _allowClose;
    private bool _pinned = true;

    public SubtitlesWindow(SubtitlesModel model, Action stop)
    {
        Model = model;
        _stop = stop;
        InitializeComponent();
        // x:Bind в Window включается при Activate(), а окно показывается без активации (не забирает фокус).
        Bindings.Update();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragArea);
        SystemBackdrop = new DesktopAcrylicBackdrop();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        }
        AppWindow.IsShownInSwitchers = false;
        PlaceAtBottom();

        foreach (var language in Enum.GetValues<TranslationLanguage>())
            LanguageBox.Items.Add(new ComboBoxItem { Content = language.Title(), Tag = language });
        SelectLanguage(App.Settings.SubtitleLanguage);

        // Прокрутка «прижата к низу», пока вы не пролистали вверх: тогда новые строки и переводы её двигают.
        Scroller.ViewChanged += (_, e) =>
        {
            if (e.IsIntermediate) return;
            _pinned = Scroller.VerticalOffset >= Scroller.ScrollableHeight - 24;
            ToLatest.Visibility = _pinned ? Visibility.Collapsed : Visibility.Visible;
        };
        Scroller.RegisterPropertyChangedCallback(ScrollViewer.ExtentHeightProperty, (_, _) =>
        {
            if (_pinned) DispatcherQueue.TryEnqueue(ScrollToEnd);
        });
        Model.Lines.CollectionChanged += (_, _) =>
        {
            if (Model.Lines.Count == 0) { _pinned = true; ToLatest.Visibility = Visibility.Collapsed; }
        };
        AppWindow.Closing += (_, args) =>
        {
            if (_allowClose) return;
            args.Cancel = true;
            _stop();
        };
    }

    public void ShowQuietly()
    {
        ApplyCaptureExclusion(App.Settings.HideFromScreenCapture);
        AppWindow.Show(activateWindow: false);
    }

    public void Hide() => AppWindow.Hide();

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    /// Скрыть окно из демонстрации экрана и записи (Windows 10 2004+).
    public void ApplyCaptureExclusion(bool hide)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        SetWindowDisplayAffinity(hwnd, hide ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
    }

    private void PlaceAtBottom()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var scale = (double)GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96;
        var width = Math.Min((int)(900 * scale), area.Width - (int)(32 * scale));
        var height = (int)(230 * scale);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            area.X + (area.Width - width) / 2, area.Y + area.Height - height - (int)(16 * scale), width, height));
    }

    private void SelectLanguage(TranslationLanguage language) =>
        LanguageBox.SelectedItem = LanguageBox.Items.OfType<ComboBoxItem>().First(i => (TranslationLanguage)i.Tag == language);

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedItem is not ComboBoxItem { Tag: TranslationLanguage language }) return;
        if (App.Settings.SubtitleLanguage == language) return;
        App.Settings.SubtitleLanguage = language;
        App.SaveSettings();
    }

    private void OnStop(object sender, RoutedEventArgs e) => _stop();

    private void ScrollToEnd() => Scroller.ChangeView(null, Scroller.ScrollableHeight, null, disableAnimation: true);

    private void OnToLatest(object sender, RoutedEventArgs e)
    {
        _pinned = true;
        ToLatest.Visibility = Visibility.Collapsed;
        ScrollToEnd();
    }

    private const uint WDA_NONE = 0, WDA_EXCLUDEFROMCAPTURE = 0x11;

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
