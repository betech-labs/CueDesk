using System.Runtime.InteropServices;
using System.Windows;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace CueDesk;

internal readonly record struct Features(bool Planning, bool Desktop)
{
    public int Count => (Planning ? 1 : 0) + (Desktop ? 1 : 0);
    public string Status => Count switch { 0 => "Paused", 2 => "All enabled", _ => Planning ? "AI only" : "Desktop only" };
    public Features ToggleAll() => Count > 0 ? new(false, false) : new(true, true);
    public bool Allows(Step? step) => Count > 0 && step != null &&
        (Desktop || step.Action is "post" or "note" or "reply");
}

internal sealed class Tray : IDisposable
{
    readonly Forms.NotifyIcon icon = new();
    readonly Forms.ContextMenuStrip menu = new();
    readonly Forms.ToolStripMenuItem all;
    readonly Forms.ToolStripMenuItem ai;
    readonly Forms.ToolStripMenuItem desktop;
    readonly Drawing.Icon[] icons = [Badge(0), Badge(1), Badge(2)];

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    static Drawing.Icon Badge(int enabled)
    {
        using var canvas = new Drawing.Bitmap(32,32);
        using (var g = Drawing.Graphics.FromImage(canvas))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(Drawing.Brushes.MidnightBlue,0,0,31,31);
            using var rim = new Drawing.Pen(Drawing.Color.Aquamarine,3);
            if (enabled > 0) g.FillPie(Drawing.Brushes.Aquamarine,4,4,23,23,-90,enabled * 180);
            g.DrawEllipse(rim,3,3,25,25);
        }
        var handle = canvas.GetHicon();
        try { using var image = Drawing.Icon.FromHandle(handle); return (Drawing.Icon)image.Clone(); }
        finally { DestroyIcon(handle); }
    }

    public Tray(MainWindow owner)
    {
        Forms.ToolStripMenuItem Add(string label, Action action)
        {
            var item = new Forms.ToolStripMenuItem(label);
            item.Click += (_,_) => { if (owner.IsEnabled) action(); };
            menu.Items.Add(item);
            return item;
        }
        Add("Show CueDesk",owner.ShowDesk);
        menu.Items.Add(new Forms.ToolStripSeparator());
        ai = Add("AI requests", owner.TogglePlanning);
        desktop = Add("Desktop actions", owner.ToggleDesktop);
        Add("Window preview", owner.ShowPreview);
        all = Add("Pause all",owner.ToggleAll);
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Self-test",owner.ToggleDiagnostics);
        Add("Exit",() => { owner.ShowDesk(); owner.Close(); });
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_,_) => owner.ShowDesk();
        Refresh(owner.Mode);
        icon.Visible = true;
    }

    public void Refresh(Features mode)
    {
        ai.Checked = mode.Planning;
        desktop.Checked = mode.Desktop;
        all.Text = mode.Count == 0 ? "Enable all" : "Pause all";
        icon.Text = "CueDesk · " + mode.Status;
        icon.Icon = icons[mode.Count];
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        foreach (var badge in icons) badge.Dispose();
    }
}

public partial class MainWindow
{
    internal Features Mode { get; private set; } = new(true, true);
    Tray? tray;
    ActivityWindow? diagnostics;
    PreviewWindow? preview;
    internal PreviewWindow? CurrentPreview => preview;

    void PreviewClick(object sender, RoutedEventArgs e) => ShowPreview();
    internal void ShowPreview()
    {
        ShowDesk();
        if (!Mode.Desktop) { Tell("Enable Desktop for window previews."); return; }
        if (preview == null)
        {
            var display = new WindowsPreviewDisplay();
            preview = new PreviewWindow(events, display, () => Desktop.Windows()
                .Where(window => display.Check(window) == PreviewAccess.Allowed).ToArray()) { Owner = this };
            preview.Closed += (_, _) => { preview = null; };
            preview.Show();
        }
        if (preview.WindowState == WindowState.Minimized) preview.WindowState = WindowState.Normal;
        preview.Activate();
    }
    internal string CheckReport()
    {
        static string Test(Func<bool> check)
        {
            try { return check() ? "Pass" : "Unavailable"; }
            catch (Exception) { return "Unavailable"; }
        }
        var local = Test(() => Plan.Parse("""[{"action":"note","text":"test"}]""").Length == 1);
        var vault = Test(() => Profile.Create(Provider.DefaultUrl, "", "probe", true).Unlock() == "probe");
        var apps = Test(() => File.Exists(Desktop.LaunchInfo("notepad").FileName)
            && File.Exists(Desktop.LaunchInfo("calculator").FileName));
        string provider = profile.Model.Length > 0 && key.Length > 0 ? "Configured locally" : "Needs model and key";
        return $"Controls     {Mode.Status}\nProvider     {provider}\n\nLocal plan parser     {local}\nWindows key protection     {vault}\nWindows app paths     {apps}";
    }

    void SetupControls(bool live)
    {
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) preview?.Stop(); };
        Closed += (_, _) => preview?.Stop();
        if (live)
        {
            Loaded += (_, _) =>
            {
                try { tray ??= new Tray(this); }
                catch (Exception) { Tell("Tray unavailable. Use the controls in this window."); }
            };
            Closed += (_, _) => { tray?.Dispose(); tray = null; };
        }
        SyncControls();
    }

    internal void ShowDesk()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    internal void ToggleAll() => ChangeMode(Mode.ToggleAll());
    internal void TogglePlanning() => ChangeMode(Mode with { Planning = !Mode.Planning });
    internal void ToggleDesktop() => ChangeMode(Mode with { Desktop = !Mode.Desktop });
    internal void ChangeMode(Features next)
    {
        Mode = next;
        if (!next.Desktop) preview?.Close();
        if (!Mode.Planning && pending != null)
        {
            pending.Cancel();
            pending = null;
        }
        SyncControls();
        RenderQueue();
        Tell(Mode.Status + " · Changes apply to this session.");
    }

    void SyncControls()
    {
        ToggleAI.IsChecked = Mode.Planning;
        ToggleLocal.IsChecked = Mode.Desktop;
        AllModes.Content = Mode.Count == 0 ? "Enable all" : "Pause all";
        Generate.IsEnabled = Mode.Planning && pending == null;
        OpenPreview.IsEnabled = Mode.Desktop;
        Restore.IsEnabled = Mode.Desktop && undo != null;
        tray?.Refresh(Mode);
        diagnostics?.Refresh();
    }

    void ToggleAIClick(object sender, RoutedEventArgs e) => TogglePlanning();
    void ToggleLocalClick(object sender, RoutedEventArgs e) => ToggleDesktop();
    void ToggleAllClick(object sender, RoutedEventArgs e) => ToggleAll();
    void CheckClick(object sender, RoutedEventArgs e) => ToggleDiagnostics();

    internal void ToggleDiagnostics()
    {
        if (diagnostics != null) { diagnostics.Close(); return; }
        ShowDiagnostics();
    }

    internal void ShowDiagnostics()
    {
        ShowDesk();
        if (diagnostics == null)
        {
            diagnostics = new ActivityWindow(this, events) { Owner = this };
            diagnostics.Closed += (_,_) => { diagnostics = null; Tests.Content = "Self-test"; };
            Tests.Content = "Close test";
            diagnostics.Show();
        }
        if (diagnostics.WindowState == WindowState.Minimized) diagnostics.WindowState = WindowState.Normal;
        diagnostics.Activate();
    }
}
