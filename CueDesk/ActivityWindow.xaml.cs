using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CueDesk;

public partial class ActivityWindow : Window
{
    readonly MainWindow host;
    readonly ActivityLog log;
    bool scheduled;
    int tests;

    internal ActivityWindow(MainWindow host, ActivityLog log)
    {
        this.host = host;
        this.log = log;
        InitializeComponent();
        Rows.ItemsSource = log.Entries;
        ((INotifyCollectionChanged)log.Entries).CollectionChanged += Changed;
        Closed += (_, _) =>
        {
            ((INotifyCollectionChanged)log.Entries).CollectionChanged -= Changed;
            Rows.ItemsSource = null;
        };
        Loaded += (_, _) => ScrollToEnd();
        Refresh();
        UpdateCount();
    }

    internal void Refresh() => Results.Text = host.CheckReport();

    void RunClick(object sender, RoutedEventArgs e)
    {
        Refresh();
        var unavailable = Results.Text.Contains("Unavailable", StringComparison.Ordinal);
        log.Add(unavailable ? "One or more checks unavailable." : "Local checks passed.",
            unavailable ? ActivityKind.Warning : ActivityKind.Check);
    }

    void TestClick(object sender, RoutedEventArgs e) =>
        log.Add($"Test button · Click {++tests}", ActivityKind.Check);

    void UpdateCount()
    {
        var count = log.Entries.Count;
        Clear.IsEnabled = Save.IsEnabled = count > 0;
        Copy.IsEnabled = Rows.SelectedItems.Count > 0;
        Feedback.Text = count == 0 ? "No events" : $"{count:N0} of {ActivityLog.Capacity:N0} events";
    }

    void Selected(object sender, SelectionChangedEventArgs e) => UpdateCount();
    void Changed(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateCount();
        if (e.Action == NotifyCollectionChangedAction.Add) ScrollToEnd();
    }

    void Resume(object sender, RoutedEventArgs e) => ScrollToEnd();
    void ScrollToEnd()
    {
        if (!IsLoaded || scheduled || Follow.IsChecked != true) return;
        scheduled = true;
        Dispatcher.InvokeAsync(() =>
        {
            scheduled = false;
            if (IsLoaded && Follow.IsChecked == true && log.Entries.Count > 0)
                Rows.ScrollIntoView(log.Entries[^1]);
        }, DispatcherPriority.Background);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            host.StopPending();
            e.Handled = true;
        }
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && Rows.IsKeyboardFocusWithin)
        {
            CopyClick(sender, e);
            e.Handled = true;
        }
    }

    void ClearClick(object sender, RoutedEventArgs e) => log.Clear();

    void CopyClick(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItems.Count == 0) return;
        try
        {
            Clipboard.SetText(ActivityLog.Format(Rows.SelectedItems.Cast<ActivityEntry>()));
            Feedback.Text = "Selection copied";
        }
        catch (Exception) { Feedback.Text = "Clipboard busy. Try again."; }
    }

    void SaveClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { FileName = "cuedesk-session.txt", Filter = "Text|*.txt" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, ActivityLog.Format(log.Entries));
            Feedback.Text = "Session log saved";
        }
        catch (Exception) { Feedback.Text = "Cannot save here. Try another folder."; }
    }
}
