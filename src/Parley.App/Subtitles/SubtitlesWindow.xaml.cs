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
    private Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController? _acrylic;
    private Microsoft.UI.Composition.SystemBackdrops.SystemBackdropConfiguration? _acrylicConfig;
    private readonly DispatcherTimer _saveBounds = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public SubtitlesWindow(SubtitlesModel model, Action stop)
    {
        Model = model;
        _stop = stop;
        InitializeComponent();
        // x:Bind в Window включается при Activate(), а окно показывается без активации (не забирает фокус).
        Bindings.Update();

        UseAlwaysActiveAcrylic();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        }
        AppWindow.IsShownInSwitchers = false;
        if (!RestoreBounds()) PlaceAtBottom();
        AppWindow.Changed += (_, change) =>
        {
            if (!AppWindow.IsVisible || !(change.DidPositionChange || change.DidSizeChange)) return;
            var p = AppWindow.Position;
            var s = AppWindow.Size;
            App.Settings.SubtitlesBounds = new WindowBounds(p.X, p.Y, s.Width, s.Height);
            _saveBounds.Stop();
            _saveBounds.Start();
        };
        _saveBounds.Tick += (_, _) => { _saveBounds.Stop(); App.SaveSettings(); };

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

    /// Обычный Acrylic без фокуса становится сплошным, а окно субтитров почти всегда без фокуса —
    /// поэтому свой контроллер с «окно всегда активно».
    private void UseAlwaysActiveAcrylic()
    {
        if (!Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported()) return;
        _acrylicConfig = new Microsoft.UI.Composition.SystemBackdrops.SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = Microsoft.UI.Composition.SystemBackdrops.SystemBackdropTheme.Dark,
        };
        _acrylic = new Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController
        {
            TintColor = Windows.UI.Color.FromArgb(255, 0x14, 0x16, 0x1A),
            TintOpacity = 0.55f,
            LuminosityOpacity = 0.85f,
        };
        _acrylic.AddSystemBackdropTarget(WinRT.CastExtensions.As<Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop>(this));
        _acrylic.SetSystemBackdropConfiguration(_acrylicConfig);
        Closed += (_, _) => { _acrylic?.Dispose(); _acrylic = null; };
    }

    /// Последнее место и размер окна — если оно всё ещё попадает на какой-нибудь экран.
    private bool RestoreBounds()
    {
        if (App.Settings.SubtitlesBounds is not { } b || b.Width < 200 || b.Height < 80) return false;
        var area = DisplayArea.GetFromRect(new Windows.Graphics.RectInt32(b.X, b.Y, b.Width, b.Height), DisplayAreaFallback.None);
        if (area is null) return false;
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(b.X, b.Y, b.Width, b.Height));
        return true;
    }

    // Перетаскивание вручную: Windows двигает окно так же, как за обычный заголовок.
    private void OnDragPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(DragArea).Properties.IsLeftButtonPressed) return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ReleaseCapture();
        SendMessage(hwnd, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    private void OnDragEnter(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) =>
        DragArea.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

    private void OnDragExit(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) =>
        DragArea.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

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
    private const uint WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
