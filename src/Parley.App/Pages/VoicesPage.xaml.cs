using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Parley.App.Pages;

public sealed partial class VoicesPage : Page
{
    public VoicesPage()
    {
        InitializeComponent();
        RememberBox.IsChecked = App.Settings.RememberVoices;
        Refresh();
        Loaded += (_, _) => App.Session.Voices.Changed += OnVoicesChanged;
        Unloaded += (_, _) => App.Session.Voices.Changed -= OnVoicesChanged;
    }

    private void OnVoicesChanged() => DispatcherQueue.TryEnqueue(Refresh);

    private void Refresh()
    {
        var voices = App.Session.Voices.Voices.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        List.ItemsSource = voices;
        Empty.Visibility = voices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DeleteAll.IsEnabled = voices.Count > 0;
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Guid id }) App.Session.Voices.Delete(id);
    }

    private void OnConfirmDeleteAll(object sender, RoutedEventArgs e)
    {
        ConfirmFlyout.Hide();
        App.Session.Voices.DeleteAll();
    }

    private void OnRememberChanged(object sender, RoutedEventArgs e)
    {
        App.Settings.RememberVoices = RememberBox.IsChecked == true;
        App.SaveSettings();
    }
}
