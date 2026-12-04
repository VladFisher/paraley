using Microsoft.UI.Xaml;
using Parley.App.Platform;
using Parley.Core;

namespace Parley.App;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();
    public static CallSession Session { get; private set; } = null!;

    private TrayIcon? _tray;
    private GlobalHotkey? _hotkey;
    private TalkKeyHook? _talkKey;
    private MainWindow? _window;
    private readonly Parley.App.Subtitles.TogglePill _pill = new();

    public static new App Current => (App)Application.Current;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log.Write($"unhandled: {e.Exception.GetType().Name}: {e.Message}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Trim();
        Log.Write($"start {typeof(App).Assembly.GetName().Version}, Windows {Environment.OSVersion.Version}");
        Settings = AppSettings.Load(AppPaths.Settings);
        Session = new CallSession(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());

        var tray = new TrayIcon(
            toggle: Session.Toggle,
            openCalls: () => ShowWindow(MainWindow.Section.Calls),
            openSettings: () => ShowWindow(MainWindow.Section.Settings),
            exit: Quit);
        Session.StateChanged += tray.SetRunning;
        Session.StateChanged += _pill.Show;
        _tray = tray;

        _hotkey = new GlobalHotkey(Session.Toggle);
        ApplyShortcut();

        _talkKey = new TalkKeyHook { Key = Settings.TalkKey };
        _talkKey.Pressed += () => Session.Voice.BeginRecording();
        _talkKey.Released += held => Session.Voice.EndRecording(held);
        _talkKey.Cancelled += () => Session.Voice.CancelRecording();
        Session.StateChanged += _ => UpdateTalkKey();
        if (Settings.MicPassthrough == MicPassthrough.Always) Session.VoiceSettingsChanged();

        // Первый запуск — сразу показываем настройки (дальше будет мастер первого запуска, этап 5).
        if (!File.Exists(AppPaths.Settings))
        {
            Settings.Save(AppPaths.Settings);
            ShowWindow(MainWindow.Section.Settings);
        }
    }

    /// Перерегистрирует сочетание после изменения в настройках. false — сочетание занято другим приложением.
    public bool ApplyShortcut()
    {
        if (_hotkey is null) return false;
        var ok = _hotkey.Register(Settings.ToggleShortcut);
        _tray?.SetShortcut(ok ? Settings.ToggleShortcut?.Display : null);
        return ok;
    }

    /// Клавиша «говорю» перехватывается, только пока идёт перевод и включена озвучка.
    public void UpdateTalkKey()
    {
        if (_talkKey is null) return;
        _talkKey.Key = Settings.TalkKey;
        _talkKey.Enabled = Session.TalkEnabled;
    }

    /// Пока в настройках записывают новое сочетание, старое не должно срабатывать.
    public void SuspendShortcut() => _hotkey?.Register(null);

    public static void SaveSettings() => Settings.Save(AppPaths.Settings);

    private void ShowWindow(MainWindow.Section section)
    {
        _window ??= new MainWindow();
        _window.Navigate(section);
        _window.AppWindow.Show();
        _window.Activate();
    }

    private void Quit()
    {
        Session.Shutdown();
        _pill.Close();
        _hotkey?.Dispose();
        _talkKey?.Dispose();
        _tray?.Dispose();
        _window?.AllowClose();
        _window?.Close();
        Log.Write("exit");
        Exit();
    }
}
