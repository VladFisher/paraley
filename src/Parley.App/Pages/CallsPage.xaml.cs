using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Parley.Core;

namespace Parley.App.Pages;

/// Строка списка звонков.
public sealed class CallItem(CallRecord call)
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public Guid Id { get; } = call.Id;

    public string DateText
    {
        get
        {
            var local = call.Started.ToLocalTime();
            var today = DateTime.Today;
            var day = local.Date == today ? "Сегодня" : local.Date == today.AddDays(-1) ? "Вчера" : local.ToString("d MMM", Ru);
            return $"{day}, {local:HH:mm}";
        }
    }

    public string DurationText => call.Duration.TotalMinutes < 1 ? "меньше минуты" : $"{(int)call.Duration.TotalMinutes} мин";

    public string ParticipantsText => call.Participants.Count == 0 ? "Только вы" : string.Join(", ", call.Participants);

    public string Preview
    {
        get
        {
            var line = call.Lines.FirstOrDefault(l => !l.Mine) ?? call.Lines.FirstOrDefault();
            return line is null ? "" : line.Translation ?? line.Original;
        }
    }

    public Visibility SummaryVisibility => call.Summary is null ? Visibility.Collapsed : Visibility.Visible;
}

public sealed partial class CallsPage : Page
{
    public CallsPage()
    {
        InitializeComponent();
        SaveBox.IsChecked = App.Settings.SaveCalls;
        Refresh();
        Loaded += (_, _) => App.Session.Calls.Changed += OnCallsChanged;
        Unloaded += (_, _) => App.Session.Calls.Changed -= OnCallsChanged;
    }

    private void OnCallsChanged() => DispatcherQueue.TryEnqueue(Refresh);

    private void Refresh()
    {
        var all = App.Session.Calls.All();
        var found = all.Where(c => CallStore.Matches(c, Search.Text)).Select(c => new CallItem(c)).ToList();
        List.ItemsSource = found;
        Count.Text = all.Count == 0 ? "" : $"Звонков: {all.Count}";
        DeleteAll.IsEnabled = all.Count > 0;
        Empty.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = Search.Text.Trim().Length > 0 ? "Ничего не нашлось"
            : !App.Settings.SaveCalls ? "Сохранение звонков выключено. Включите его внизу."
            : "Здесь появятся звонки с синхронным переводом: расшифровка сохраняется, когда режим выключают.";
    }

    private void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Refresh();

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is CallItem item) App.Current.OpenCall(item.Id);
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid id }) App.Current.OpenCall(id);
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid id } && App.Session.Calls.Get(id) is { } call)
            Clipboard.Copy(call.Transcript(withTranslation: true));
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid id }) App.Session.Calls.Delete(id);
    }

    private void OnConfirmDeleteAll(object sender, RoutedEventArgs e)
    {
        ConfirmFlyout.Hide();
        App.Session.Calls.DeleteAll();
    }

    private void OnSaveChanged(object sender, RoutedEventArgs e)
    {
        App.Settings.SaveCalls = SaveBox.IsChecked == true;
        App.SaveSettings();
        Refresh();
    }
}

/// Текст в буфер обмена.
public static class Clipboard
{
    public static void Copy(string text)
    {
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }
}
