using System.Windows.Input;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Parley.App.Platform;

/// Значок в трее: левый щелчок включает и выключает перевод, правый — меню.
public sealed class TrayIcon : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly ToggleMenuFlyoutItem _toggleItem;
    private readonly MenuFlyoutItem _shortcutItem;
    private readonly GeneratedIconSource _iconSource;

    public TrayIcon(Action toggle, Action openCalls, Action openSettings, Action exit)
    {
        _toggleItem = new ToggleMenuFlyoutItem { Text = "Синхронный перевод" };
        _toggleItem.Click += (_, _) => toggle();
        _shortcutItem = new MenuFlyoutItem { IsEnabled = false };

        var calls = new MenuFlyoutItem { Text = "Звонки", Icon = new SymbolIcon(Symbol.Phone) };
        calls.Click += (_, _) => openCalls();
        var settings = new MenuFlyoutItem { Text = "Настройки", Icon = new SymbolIcon(Symbol.Setting) };
        settings.Click += (_, _) => openSettings();
        var quit = new MenuFlyoutItem { Text = "Выход" };
        quit.Click += (_, _) => exit();

        var menu = new MenuFlyout();
        foreach (var item in new MenuFlyoutItemBase[]
                 { _toggleItem, _shortcutItem, new MenuFlyoutSeparator(), calls, settings, new MenuFlyoutSeparator(), quit })
            menu.Items.Add(item);

        _iconSource = new GeneratedIconSource
        {
            Text = "P",
            Foreground = new SolidColorBrush(Colors.White),
            Background = new SolidColorBrush(IdleColor),
        };
        _icon = new TaskbarIcon
        {
            ToolTipText = "Parley — перевод выключен",
            IconSource = _iconSource,
            ContextMenuMode = ContextMenuMode.SecondWindow,
            ContextFlyout = menu,
            NoLeftClickDelay = true,
            LeftClickCommand = new Command(toggle),
        };
        _icon.ForceCreate();
    }

    private static readonly Windows.UI.Color IdleColor = Windows.UI.Color.FromArgb(255, 0, 103, 192);
    private static readonly Windows.UI.Color LiveColor = Windows.UI.Color.FromArgb(255, 15, 123, 15);

    public void SetRunning(bool running)
    {
        _toggleItem.IsChecked = running;
        _iconSource.Background = new SolidColorBrush(running ? LiveColor : IdleColor);
        _icon.ToolTipText = running ? "Parley — перевод включён" : "Parley — перевод выключен";
    }

    public void SetShortcut(string? display)
    {
        _shortcutItem.Text = display is null ? "Сочетание не задано или занято" : display;
    }

    public void Dispose() => _icon.Dispose();

    private sealed class Command(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}
