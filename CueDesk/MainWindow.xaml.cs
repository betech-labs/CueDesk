using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace CueDesk;

public partial class MainWindow : Window
{
    readonly ReviewQueue queue = new();
    PlanOrigin origin;
    string OriginLabel => origin switch
    {
        PlanOrigin.Model => "AI plan",
        PlanOrigin.Import => "Imported JSON",
        PlanOrigin.Example => "Offline example",
        _ => throw new InvalidOperationException()
    };
    readonly ActivityLog events = new();
    internal ActivityLog Session => events;
    Profile profile = new(Provider.DefaultUrl, "", "");
    string key = "";
    CancellationTokenSource? pending;
    Action? undo;
    bool edited;

    public MainWindow() : this(true) { }
    internal MainWindow(bool loadProfile)
    {
        InitializeComponent();
        try
        {
            var saved = loadProfile ? Profile.Load() : profile;
            key = saved.Unlock();
            profile = saved with { Url = Provider.Normalize(saved.Url) };
        }
        catch (Exception) { Tell("Saved settings unavailable. Reconnect your provider."); }
        SetupControls(loadProfile);
        UpdateLabel();
        if (events.Entries.Count == 0) Tell("Ready. Start with Writing or X draft. Both work offline.");
        foreach (var field in new[]{ Post, Reply, Notes })
            field.TextChanged += (_, _) => edited = true;
        Closing += (_, e) =>
        {
            if (loadProfile && edited && MessageBox.Show(this, "Close without exporting your latest edits?", "Unsaved draft",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                e.Cancel = true;
            if (!e.Cancel) pending?.Cancel();
        };
        RenderQueue();
    }

    void UpdateLabel() => ProviderLabel.Text = new Uri(profile.Url).Host +
        (key.Length > 0 && profile.Model.Length > 0 ? "  /  " + profile.Model : "");

    void Tell(string message, ActivityKind kind = ActivityKind.State, string? logText = null)
    {
        Status.Text = message;
        events.Add(logText ?? message, kind);
    }

    void Cancel()
    {
        pending?.Cancel();
        pending = null;
        Generate.IsEnabled = Mode.Planning;
        queue.Stop();
        RenderQueue();
    }

    void StopClick(object sender, RoutedEventArgs e) => StopPending();
    internal void StopPending()
    {
        preview?.Stop();
        Cancel();
        Tell("Stopped. Existing drafts and completed actions were kept.");
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) StopClick(sender, e);
    }

    void SettingsClick(object sender, RoutedEventArgs e)
    {
        if (pending != null) Cancel();
        var dialog = new Settings(profile, key, Mode.Planning) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        profile = dialog.Value;
        key = dialog.Key;
        UpdateLabel();
        SyncControls();
        Tell(key.Length > 0 ? "Provider saved." : "No API key configured. Offline examples are available.");
    }

    async void PlanClick(object sender, RoutedEventArgs e)
    {
        if (!Mode.Planning) return;
        if (key.Length == 0 || profile.Model.Length == 0)
        {
            SettingsClick(sender, e);
            if (key.Length == 0 || profile.Model.Length == 0) return;
        }
        var brief = Brief.Text.Trim();
        if (brief.Length == 0) { Tell("Enter your task first."); return; }
        if (MessageBox.Show(this,
            $"Send the task description to {profile.Url} using {profile.Model}?\n\nModel charges may apply. No window titles or scratchpad contents are included.",
            "Create plan", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            != MessageBoxResult.OK) return;
        Cancel();
        using var request = new CancellationTokenSource();
        pending = request;
        Generate.IsEnabled = false;
        Tell("Waiting for the model. Press Esc to cancel.");
        try
        {
            var raw = await Provider.Request(profile.Url, key, profile.Model, brief, request.Token);
            if (pending == request) LoadPlan(raw, PlanOrigin.Model);
        }
        catch (InvalidDataException ex) { if (pending == request) Tell(ex.Message, ActivityKind.Warning, "Provider request rejected."); }
        catch (Exception) { if (pending == request) Tell("Model request failed. Check connection, provider and model."); }
        finally
        {
            if (pending == request) { pending = null; Generate.IsEnabled = Mode.Planning; }
        }
    }

    internal void LoadPlan(string raw, PlanOrigin source)
    {
        try
        {
            queue.Load(raw);
            origin = source;
            Tell($"{OriginLabel} · Review each step before running it.");
        }
        catch (Exception) { Tell("Invalid or unsupported plan. No action was run.", ActivityKind.Warning); }
        RenderQueue();
    }

    void ImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "CueDesk JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        Cancel();
        try
        {
            using var file = File.OpenRead(dialog.FileName);
            if (file.Length > 256000) throw new InvalidDataException();
            using var reader = new StreamReader(file);
            LoadPlan(reader.ReadToEnd(), PlanOrigin.Import);
        }
        catch (Exception) { Tell("Could not open that plan. Choose a small UTF-8 JSON file."); }
    }

    void Example(object sender, RoutedEventArgs e) => ShowExample((string)((Button)sender).Tag);
    internal void ShowExample(string name)
    {
        Cancel();
        LoadPlan(name switch
        {
            "draft" => """
                [{"action":"post","text":"My AI saw me rename a button five times and decided I needed a new home.\n\nWhich pet would yours put up for adoption? Take the 12-question quiz. Link in the first reply."},
                 {"action":"reply","text":"[Paste your tracked link here]\n\nNo login or chat history required. The optional Skill lets you compare the result with your real projects."}]
                """,
            "tile" => """[{"action":"tile"}]""",
            _ => """
                [{"action":"notepad"},{"action":"note","text":"1. Who is this for?\n2. What problem did you solve?\n3. Show one concrete example.\n4. Give the reader one next step."}]
                """
        }, PlanOrigin.Example);
    }

    void RenderQueue()
    {
        QueuePanel.Children.Clear();
        var next = queue.Next;
        SourceBadge.Visibility = queue.Steps.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SourceBadge.Text = queue.Steps.Length == 0 ? "" : $"Source · {OriginLabel}";
        Skip.IsEnabled = next != null;
        Run.IsEnabled = Mode.Allows(next);
        Count.Text = queue.Steps.Length == 0 ? "Idle" : $"{queue.Position} / {queue.Steps.Length} reviewed";
        Run.Content = next?.Action is "note" or "post" or "reply" ? "Add to draft" : "Run next";
        if (next != null && !Run.IsEnabled) Run.Content = Mode.Count == 0 ? "Paused" : "Desktop paused";
        WindowsPicker.Visibility = Mode.Desktop && next?.Action == "tile" ? Visibility.Visible : Visibility.Collapsed;
        if (Mode.Desktop && next?.Action == "tile") RefreshClick(this, new RoutedEventArgs());
        else { LeftWindow.ItemsSource = null; RightWindow.ItemsSource = null; }
        if (next == null)
        {
            QueuePanel.Children.Add(new TextBlock { Style = (Style)FindResource("Hint"),
                Text = queue.Steps.Length > 0 ? "All steps reviewed." :
                    "Your next steps will appear here. Nothing runs automatically." });
            return;
        }
        for (int i = queue.Position; i < queue.Steps.Length; i++)
        {
            var step = queue.Steps[i];
            var block = new TextBlock { Text = $"{i+1:00}    {step.Label}", TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource(i == queue.Position ? "Mint" : "Soft"),
                Margin = new Thickness(0, 4, 4, 6) };
            QueuePanel.Children.Add(block);
            if (step.Text != null)
                QueuePanel.Children.Add(new TextBlock { Text = step.Text, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 6, 12) });
        }
        ((ScrollViewer)QueuePanel.Parent).ScrollToTop();
    }

    void RefreshClick(object sender, RoutedEventArgs e)
    {
        if (!Mode.Desktop) return;
        var windows = Desktop.Windows();
        LeftWindow.ItemsSource = windows;
        RightWindow.ItemsSource = windows;
    }

    void RunClick(object sender, RoutedEventArgs e) => ApplyNext();
    internal void ApplyNext()
    {
        if (!Mode.Allows(queue.Next)) return;
        try
        {
            var label = queue.Next?.Label;
            queue.Advance(step =>
            {
                switch (step.Action)
                {
                    case "tile":
                        undo = Desktop.Tile(LeftWindow.SelectedItem as WindowChoice, RightWindow.SelectedItem as WindowChoice);
                        Restore.IsEnabled = true;
                        break;
                    case "note": case "post": case "reply":
                        var box = step.Action == "post" ? Post : step.Action == "reply" ? Reply : Notes;
                        box.AppendText((box.Text.Length > 0 ? "\n\n" : "") + step.Text);
                        box.ScrollToEnd();
                        break;
                    default: Process.Start(Desktop.LaunchInfo(step.Action))?.Dispose(); break;
                }
            });
            Tell($"Completed · {label}", ActivityKind.Step, $"{OriginLabel} · Approved and completed · {label}");
            RenderQueue();
        }
        catch (InvalidDataException ex) { Tell(ex.Message, ActivityKind.Warning, "Desktop action unavailable."); }
        catch (Exception) { Tell("Could not complete this step. Check Windows permissions."); }
    }

    void SkipClick(object sender, RoutedEventArgs e)
    {
        queue.Advance(step => Tell($"{OriginLabel} · Skipped · {step.Label}", ActivityKind.Step));
        RenderQueue();
    }

    void UndoClick(object sender, RoutedEventArgs e)
    {
        if (!Mode.Desktop) return;
        try { undo?.Invoke(); Tell("Layout restored."); undo = null; Restore.IsEnabled = false; }
        catch (Exception) { Tell("Restore both original windows to normal size and try again."); }
    }

    internal static string Advice(string post, string reply) => DraftBatch.Advice(post,reply);

    void DraftChanged(object sender, TextChangedEventArgs e)
    {
        if (DraftAdvice == null || Post == null || Reply == null) return;
        DraftAdvice.Text = Advice(Post.Text, Reply.Text);
        DraftAdvice.Visibility = DraftAdvice.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void CopyClick(object sender, RoutedEventArgs e)
    {
        var text = (((Button)sender).Tag as string) switch { "post" => Post.Text, "reply" => Reply.Text, _ => Notes.Text };
        if (string.IsNullOrWhiteSpace(text)) { Tell("This field is empty."); return; }
        if (text.Contains(DraftBatch.Placeholder)) { Tell("Replace the example link first."); return; }
        try { Clipboard.SetText(text); Tell("Copied to clipboard."); }
        catch (Exception) { Tell("Clipboard busy. Try again."); }
    }

    internal string Markdown() => $"## Main post\n\n{Post.Text}\n\n## First reply\n\n{Reply.Text}\n\n## Notes\n\n{Notes.Text}\n";
    void ExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { FileName = "draft.md", Filter = "Markdown|*.md" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, Markdown());
            edited = false;
            Tell("Draft exported.");
        }
        catch (Exception) { Tell("Unable to write the draft. Choose another folder."); }
    }

    void HistoryClick(object sender, RoutedEventArgs e) => ShowDiagnostics();

    void LinkClick(object sender, RoutedEventArgs e) => Visit((string)((Button)sender).Tag);

    internal static string ServiceUrl(string name) => name switch
    {
        "bestapi" => "https://bestapi.fugue.pro/",
        "yesir" => "https://yesir.fugue.pro/",
        "fugue" => "https://fugue.pro/",
        "x" => "https://x.com/",
        _ => throw new ArgumentException()
    };

    internal static void Visit(string name)
    {
        string url = ServiceUrl(name);
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception) { MessageBox.Show("Unable to open the default browser."); }
    }
}
