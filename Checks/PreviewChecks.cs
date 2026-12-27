using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using CueDesk;

internal static partial class Program
{
    sealed class FakeDisplay : IPreviewDisplay
    {
        public int Starts, Updates, Stops, Checks;
        public PreviewAccess Access = PreviewAccess.Allowed;
        public int FailOn;
        public bool FailUpdate, FailSize, FailStart;
        public (int Width, int Height) Dimensions = (900, 600);
        public PreviewBounds Bounds;
        public PreviewAccess Check(WindowChoice source) => ++Checks == FailOn ? PreviewAccess.Protected : Access;
        public IntPtr Register(IntPtr destination, WindowChoice source) => FailStart ? 0 : ++Starts;
        public (int Width, int Height) Size(IntPtr thumbnail) =>
            FailSize ? throw new InvalidDataException() : Dimensions;
        public void Show(IntPtr thumbnail, PreviewBounds area)
        {
            if (FailUpdate) throw new InvalidDataException();
            Updates++;
            Bounds = area;
        }
        public void Remove(IntPtr thumbnail) => Stops++;
    }

    static void CheckPreviews(bool compositor)
    {
        var normal = new PreviewBounds(20, 30, 620, 430);
        Expect(normal.Fit(900, 600) == normal, "relative preview position");
        Expect(normal.Fit(900, 300) == new PreviewBounds(20, 130, 620, 330), "wide preview");
        Expect(normal.Fit(300, 600) == new PreviewBounds(220, 30, 420, 430), "portrait preview");
        Expect(normal.Fit(1, 4000).Width == 1, "extreme aspect");
        Reject(() => normal.Fit(0, 1));
        Reject(() => default(PreviewBounds).Fit(10, 5));
        var source = new WindowChoice(2, 7, "private test title");
        var view = new FakeDisplay();
        using var session = new PreviewSession(view);
        Reject(() => session.Start(0, source, normal));
        Reject(() => session.Start(source.Handle, source, normal));
        foreach (var status in new[] { PreviewAccess.Protected, PreviewAccess.Unavailable, (PreviewAccess)42 })
        {
            view.Access = status;
            Reject(() => session.Start(1, source, normal));
            Expect(!session.Active && view.Starts == 0 && view.Updates == 0, "fail closed before registration");
        }
        view.Access = PreviewAccess.Allowed;
        view.FailOn = view.Checks + 2;
        Reject(() => session.Start(1, source, normal));
        Expect(view.Starts == 1 && view.Stops == 1 && view.Updates == 0, "permission change during registration");
        view.FailStart = true;
        Reject(() => session.Start(1, source, normal));
        view.FailStart = false;
        session.Start(1, source, normal);
        session.Refresh(normal);
        Expect(session.Active && view.Updates == 1, "no redraw for unchanged bounds");
        view.Dimensions = (300, 600);
        session.Refresh(normal);
        Expect(view.Updates == 2 && view.Bounds.Width == 200, "source resize");
        session.Refresh(new(0, 0, 350, 210));
        Expect(view.Updates == 3 && view.Bounds.Width == 105, "preview resize");
        view.Access = PreviewAccess.Protected;
        Reject(() => session.Refresh(normal));
        Expect(!session.Active && view.Stops == 2, "protection stops a running preview");
        view.Access = PreviewAccess.Allowed;
        session.Refresh(normal);
        Expect(!session.Active && view.Starts == 2, "no automatic restart");
        view.FailSize = true;
        Reject(() => session.Start(1, source, normal));
        view.FailSize = false;
        view.FailUpdate = true;
        Reject(() => session.Start(1, source, normal));
        view.FailUpdate = false;
        session.Start(1, source, normal);
        session.Start(1, source, normal);
        session.Dispose();
        session.Dispose();
        Expect(!session.Active && view.Starts == view.Stops, "each registration released once");
        Reject(() => Plan.Parse("""[{"action":"preview"}]"""));
        if (File.Exists("examples/preview.json"))
        {
            var demo = Plan.Parse(File.ReadAllText("examples/preview.json"));
            Expect(demo.Length == 3 && demo.All(x => x.Action == "note"), "offline demo is notes only");
        }
        Reject(() => Plan.Parse("""[{"action":"note","text":"x","origin":"user"}]"""));
        var log = new ActivityLog();
        var picker = new PreviewWindow(log, view, () => [source]);
        picker.RefreshWindows();
        Expect(!picker.StartStop.IsEnabled && picker.SourceList.SelectedIndex == -1, "no implicit source");
        picker.SourceList.SelectedItem = source;
        Expect(picker.StartStop.IsEnabled && !picker.Active, "selection must be explicitly started");
        picker.RefreshWindows();
        Expect(!picker.StartStop.IsEnabled && picker.SourceList.SelectedIndex == -1, "refresh clears source");
        picker.Close();
        var empty = new PreviewWindow(log, view, () => []);
        empty.RefreshWindows();
        Expect(!empty.StartStop.IsEnabled && empty.Headline.Text.Contains("No windows"), "empty list state");
        empty.Close();
        var host = new MainWindow(false);
        Expect(Provider.DefaultUrl == "https://bestapi.fugue.pro/v1", "default model endpoint");
        foreach (var (button,url) in new[] {
            (host.BestApiLink, "https://bestapi.fugue.pro/"),
            (host.YesirLink, "https://yesir.fugue.pro/"),
            (host.FugueLink, "https://fugue.pro/")
        })
        {
            Expect(MainWindow.ServiceUrl((string)button.Tag) == url, "featured service URL");
            Expect(!host.Markdown().Contains(url), "no sponsored text in draft");
        }
        Expect(host.OpenPreview.IsEnabled, "ready to open");
        host.ToggleDesktop();
        Expect(!host.OpenPreview.IsEnabled && host.CurrentPreview == null, "desktop blocks previews");
        host.ToggleDesktop();
        foreach (var origin in new[] { PlanOrigin.Import, PlanOrigin.Model, PlanOrigin.Example })
        {
            string label = origin switch { PlanOrigin.Import => "Imported JSON", PlanOrigin.Model => "AI plan", _ => "Offline example" };
            host.LoadPlan("""[{"action":"note","text":"private words"}]""",origin);
            Expect(host.SourceBadge.Text.Contains(label) && host.Notes.Text.Length == 0, "origin visible before approval");
            host.ApplyNext();
            Expect(host.Session.Entries[^1].Message.Contains(label) && !host.Session.Entries[^1].Message.Contains("private words"), "origin only in history");
            host.Notes.Clear();
        }
        host.LoadPlan("""[{"action":"preview"}]""",PlanOrigin.Model);
        Expect(host.SourceBadge.Visibility == Visibility.Collapsed && !host.Run.IsEnabled && !host.OpenPreview.IsPressed,
            "rejected plan clears stale origin");
        host.StopPending();
        Expect(host.SourceBadge.Text == "" && host.CurrentPreview == null, "cancelled source is cleared");
        if (compositor) CheckLocalComposition(normal);
    }

    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr ownTestWindow, uint affinity);

    // Deliberately use a separate, disposable process for the cross-process test.
    static int RunFixture()
    {
        var app = new Application();
        var form = new Window
        {
            Title = "CueDesk synthetic source", Left = -9000, Top = -9000,
            ShowActivated = false, Width = 640, Height = 400, Content = "Local preview fixture"
        };
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) => form.Close();
        timer.Start();
        return app.Run(form);
    }

    static void CheckExternalFixture(IntPtr dest, WindowsPreviewDisplay display, PreviewBounds area)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Checks.exe");
        using var child = Process.Start(new ProcessStartInfo(exe, "--fixture")
            { UseShellExecute = false, CreateNoWindow = true }) ?? throw new InvalidOperationException();
        try
        {
            Expect(SpinWait.SpinUntil(() => { child.Refresh(); return child.MainWindowHandle != IntPtr.Zero; }, 6000),
                "fixture started");
            var source = Desktop.Windows().Single(s => s.Pid == child.Id);
            Expect(display.Check(source) == PreviewAccess.Allowed, "separate process can be previewed");
            using var session = new PreviewSession(display);
            session.Start(dest, source, area);
            Expect(session.Active, "cross-process DWM");
            child.CloseMainWindow();
            Expect(child.WaitForExit(4000), "owned fixture exited");
            Reject(() => session.Refresh(area));
            Expect(!session.Active, "disconnected without switching to another app");
        }
        finally { if (!child.HasExited) child.Kill(); }
    }

    // Local opt-in test. Both windows belong to this test process.
    static void CheckLocalComposition(PreviewBounds area)
    {
        static Window Fixture(string text) => new()
        {
            ShowInTaskbar = false, ShowActivated = false, Left = -9000, Top = -9000,
            Width = 690, Height = 520, Title = "CueDesk fixture", Content = text
        };
        var original = Fixture("Synthetic local content");
        var target = Fixture("Destination");
        try
        {
            original.Show();
            target.Show();
            var source = new WindowChoice(new WindowInteropHelper(original).Handle, Environment.ProcessId, "Fixture");
            var display = new WindowsPreviewDisplay();
            var dest = new WindowInteropHelper(target).Handle;
            CheckExternalFixture(dest, display, area);
            Expect(display.Check(source with { Pid = -1 }) == PreviewAccess.Unavailable, "stale process");
            Expect(display.Check(source) == PreviewAccess.Allowed, "ordinary fixture is available");
            using var session = new PreviewSession(display);
            session.Start(dest, source, area);
            Expect(session.Active, "real DWM thumbnail registered");
            original.Height = 410;
            session.Refresh(area);
            original.Close();
            Reject(() => session.Refresh(area));
            Expect(!session.Active, "closed fixture released");
            var restricted = Fixture("Local access test");
            try
            {
                restricted.Show();
                var testSource = new WindowChoice(new WindowInteropHelper(restricted).Handle, Environment.ProcessId, "Non-public fixture");
                var log = new ActivityLog();
                var preview = new PreviewWindow(log, display, () => [testSource]) {
                    ShowActivated = false, Left = -9000, Top = -9000
                };
                preview.Show();
                try
                {
                    preview.RefreshWindows();
                    preview.UpdateLayout();
                    void Start()
                    {
                        preview.SourceList.SelectedItem = testSource;
                        preview.StartStop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    Start();
                    Expect(preview.Active && !preview.SourceList.IsEnabled && !preview.RefreshList.IsEnabled, "preview UI starts");
                    preview.Pin.IsChecked = true;
                    Expect(preview.Topmost, "pin applies only to preview");
                    preview.Pin.IsChecked = false;
                    Expect(!preview.Topmost, "unpin");
                    preview.Stop();
                    Expect(!preview.Active && !preview.StartStop.IsEnabled && preview.SourceList.SelectedIndex == -1, "stop forgets selection");
                    Start();
                    restricted.WindowState = WindowState.Minimized;
                    preview.Redraw();
                    Expect(!preview.Active, "minimizing source detaches preview");
                    restricted.WindowState = WindowState.Normal;
                    preview.Redraw();
                    Expect(!preview.Active, "restoring source never auto-restarts");
                    Start();
                    preview.WindowState = WindowState.Minimized;
                    Expect(!preview.Active, "minimizing preview detaches source");
                    preview.WindowState = WindowState.Normal;
                    preview.UpdateLayout();
                    Start();
                    Expect(preview.Active, "explicit restart");
                    // Only enable protection on this test's own window. It stays enabled until close.
                    Expect(SetWindowDisplayAffinity(testSource.Handle, 0x11), "protect synthetic test window");
                    preview.Redraw();
                    Expect(!preview.Active && preview.Headline.Text.Contains("unavailable"), "real protection change stops preview");
                    Expect(display.Check(testSource) != PreviewAccess.Allowed, "protected fixture denied");
                    Start();
                    Expect(!preview.Active && preview.SourceList.SelectedIndex == -1, "cannot reopen protected fixture");
                    Expect(!ActivityLog.Format(log.Entries).Contains(testSource.Caption), "no title in logs");
                }
                finally { preview.Close(); }
            }
            finally { restricted.Close(); }
            Console.WriteLine("Local window compositor test passed.");
        }
        finally
        {
            if (original.IsVisible) original.Close();
            target.Close();
        }
    }
}
