using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Parley.App.Pages;

namespace Parley.App;

/// Окно «Звонки / Голоса / Настройки». Закрытие прячет окно — Parley продолжает работать в трее.
public sealed partial class MainWindow : Window
{
    public enum Section { Calls, Voices, Settings }

    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "parley.ico"));
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        // Windows 11 — Mica; Windows 10 — Acrylic.
        SystemBackdrop = MicaController.IsSupported() ? new MicaBackdrop() : new DesktopAcrylicBackdrop();
        Platform.WindowSizing.ResizeLogical(this, 980, 700);
        AppWindow.Closing += (_, args) =>
        {
            if (_allowClose) return;
            args.Cancel = true;
            AppWindow.Hide();
        };
    }

    public void AllowClose() => _allowClose = true;

    public void Navigate(Section section)
    {
        var tag = section.ToString();
        Nav.SelectedItem = Nav.MenuItems.Concat(Nav.FooterMenuItems)
            .OfType<NavigationViewItem>()
            .First(item => (string)item.Tag == tag);
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var page = ((args.SelectedItem as NavigationViewItem)?.Tag as string) switch
        {
            "Voices" => typeof(VoicesPage),
            "Settings" => typeof(SettingsPage),
            _ => typeof(CallsPage),
        };
        if (ContentFrame.CurrentSourcePageType != page) ContentFrame.Navigate(page);
    }
}
