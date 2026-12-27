using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using CueDesk;

internal sealed class Fake : HttpMessageHandler
{
    public int Calls;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        Calls++;
        if (req.Headers.Authorization?.ToString() != "Bearer sample" || req.RequestUri?.Host != "test.invalid")
            throw new Exception("Origin or authorization mismatch");
        if (req.RequestUri.AbsolutePath == "/v1/models" && req.Method == HttpMethod.Get)
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"data":[{"id":"abc"},{"id":"abc"}]}""") };
        if (req.Method != HttpMethod.Post || req.RequestUri.AbsolutePath != "/v1/chat/completions")
            throw new Exception("Wrong request");
        using var doc = JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
        if (doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString() != "hello")
            throw new Exception("Wrong brief");
        if (doc.RootElement.GetProperty("model").GetString() == "fail")
            return new(HttpStatusCode.Unauthorized) { Content = new StringContent("private") };
        return new(HttpStatusCode.OK) { Content = new StringContent("""
            {"choices":[{"message":{"content":"[{\"action\":\"note\",\"text\":\"ok\"}]"}}]}
            """) };
    }
}

internal static partial class Program
{
    static int total;
    static void Expect(bool ok, string label)
    {
        if (!ok) throw new Exception("Failed: " + label);
        total++;
    }
    static void Reject(Action operation)
    {
        try { operation(); }
        catch (Exception e) when (e is InvalidDataException or JsonException or InvalidOperationException
            or System.Security.Cryptography.CryptographicException) { total++; return; }
        throw new Exception("Rejection expected.");
    }

    static async Task Requests()
    {
        var fake = new Fake();
        using var cli = new HttpClient(fake);
        const string origin = "https://test.invalid/v1/";
        Expect(await Provider.Request(origin, "sample", null, null, default, cli) == "abc", "models");
        var raw = await Provider.Request(origin,"sample","abc","hello",default,cli);
        Expect(Plan.Parse(raw)[0].Text == "ok", "chat completions");
        try
        {
            await Provider.Request(origin,"sample","fail","hello",default,cli);
            throw new Exception("Unexpected success");
        }
        catch (InvalidDataException ex) { Expect(!ex.Message.Contains("private"), "redaction"); }
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try
        {
            await Provider.Request(origin,"sample","abc","hello",cancel.Token,cli);
            throw new Exception("Expected cancel");
        }
        catch (OperationCanceledException) { total++; }
        Expect(fake.Calls == 3, "cancelled request never reaches transport");
    }

    static void CheckActivity(MainWindow host, bool preview)
    {
        var log = new ActivityLog();
        for (int i = 1; i <= ActivityLog.Capacity + 81; i++) log.Add($"Item {i}");
        Expect(log.Entries.Count == ActivityLog.Capacity && log.Entries[0].Number == 82, "bounded log");
        var lines = ActivityLog.Format([log.Entries[16],log.Entries[0]]).Split(Environment.NewLine);
        Expect(lines.Length == 2 && lines[0].EndsWith("Item 82"), "selection chronology");
        log.Clear();
        Expect(log.Entries.Count == 0, "clear log");
        var window = new ActivityWindow(host, log);
        Expect(window.Follow.IsChecked == true && !window.Save.IsEnabled, "log initial state");
        var panel = (FrameworkElement)window.Content;
        log.Add("Local checks passed.",ActivityKind.Check);
        log.Add("Review each step before running it.");
        log.Add("Completed · Main post", ActivityKind.Step);
        log.Add("Desktop action unavailable.", ActivityKind.Warning);
        window.Probe.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(log.Entries[^1].Message.Contains("Click 1"), "test button");
        Expect(window.Save.IsEnabled && !window.Copy.IsEnabled, "can save");
        window.Follow.IsChecked = false;
        window.Rows.SelectedIndex = 1;
        Expect(window.Copy.IsEnabled && window.Rows.SelectedItems.Count == 1, "row selection");
        for (int i = 1; i <= 1200; i++) log.Add("Local check",ActivityKind.Check);
        Expect(window.Rows.SelectedIndex == 1 && window.Rows.Items.Count == 1205, "paused view retains selection");
        panel.Measure(new Size(750,605));
        panel.Arrange(new Rect(0,0,750,605));
        panel.UpdateLayout();
        if (preview)
        {
            Directory.CreateDirectory("dist");
            var bmp = new RenderTargetBitmap(750,605,96,96,PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var ctx = visual.RenderOpen())
            {
                ctx.DrawRectangle(window.Background,null,new Rect(0,0,750,605));
                ctx.DrawRectangle(new VisualBrush(panel),null,new Rect(20,20,710,565));
            }
            bmp.Render(visual);
            using var output = File.Create("dist/self-test.png");
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            enc.Save(output);
        }
        window.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(window.Rows.Items.Count == 0 && !window.Clear.IsEnabled && !window.Copy.IsEnabled, "clear view");
        window.Close();
        log.Add("Later entry");
        Expect(window.Rows.Items.Count == 0, "closed view detached");
    }

    static void CheckDraftBatch()
    {
        const string post = """[{"action":"post","text":"Try it."},{"action":"note","text":"internal"}]""";
        using var parsed = JsonDocument.Parse(DraftBatch.Prepare(post));
        var root = parsed.RootElement;
        Expect(root.GetProperty("state").GetString() == "draft_ready" &&
            root.GetProperty("schemaVersion").GetInt32() == 1, "versioned draft only");
        Expect(root.GetProperty("firstReply").ValueKind == JsonValueKind.Null &&
            root.GetProperty("notes")[0].GetString() == "internal", "optional reply and notes");
        const string example = """[{"action":"post","text":"链接在第一条评论里"},{"action":"reply","text":"https://example.org/go/slug\n\nExample."}]""";
        using var chinese = JsonDocument.Parse(DraftBatch.Prepare(example));
        Expect(chinese.RootElement.GetProperty("post").GetString() == "链接在第一条评论里", "localized link pointer");
        foreach (var invalid in new[]
        {
            "[]", "{}", "[null]",
            """[{"action":"post","text":"a"},{"action":"tile"}]""",
            """[{"action":"post","text":"a"},{"action":"notepad"}]""",
            """[{"action":"note","text":"a"}]""",
            """[{"action":"post","text":"a"},{"action":"post","text":"b"}]""",
            """[{"action":"post","text":"a"},{"action":"reply","text":"b"},{"action":"reply","text":"c"}]""",
            """[{"action":"post","text":"https://example.org/"}]""",
            """[{"action":"post","text":"Look at example.org"}]""",
            """[{"action":"post","text":"a"},{"action":"reply","text":"[Paste your tracked link here]"}]""",
            """[{"action":"post","text":"Link in first reply"}]""",
            example.Replace("第一条评论", "这里"), example.Replace("https://","http://"),
            example.Replace("https://","https://name@"), example.Replace("example.org", "localhost"),
            example.Replace("example.org", "127.0.0.1"), example.Replace("https://", "visit https://"),
            example.Replace("Example.", "https://example.org/other"),
            example.Replace("example.org", "example.org:4567")
        }) Reject(() => DraftBatch.Prepare(invalid));

        var folder = Path.Combine("dist","batch-checks",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var input = Path.Combine(folder,"in.json");
        var output = Path.Combine(folder,"out.json");
        int Run() => DraftBatch.Run(["--prepare",input,output]);
        Expect(DraftBatch.Run(["--other"]) == 2 && DraftBatch.Run(["--prepare",input]) == 2, "usage");
        Expect(DraftBatch.Run(["--prepare",input, output + ".exe"]) == 2, "JSON files only");
        Expect(DraftBatch.Run(["--prepare",input, output + ":other.json"]) == 2, "no stream names");
        Expect(DraftBatch.Run(["--prepare",@"\\server.invalid\draft.json",output]) == 2, "no network paths");
        Expect(Run() == 5 && !File.Exists(output), "missing input");
        File.WriteAllText(input, "malformed");
        Expect(Run() == 3 && !File.Exists(output), "malformed plan");
        File.WriteAllBytes(input,[0xff,0xff]);
        Expect(Run() == 3 && !File.Exists(output), "bad UTF8");
        File.WriteAllBytes(input,new byte[256001]);
        Expect(Run() == 3 && !File.Exists(output), "oversize input");
        File.WriteAllText(input, example, new System.Text.UTF8Encoding(true));
        Expect(Run() == 0 && File.ReadAllBytes(output).SequenceEqual(DraftBatch.Prepare(example)), "prepare UTF8 with BOM");
        File.WriteAllText(input, post);
        Expect(Run() == 4 && File.ReadAllBytes(output).SequenceEqual(DraftBatch.Prepare(example)), "never replace output");
        var race = Path.Combine(folder,"race.json");
        var codes = new int[8];
        Parallel.For(0,8,i => codes[i] = DraftBatch.Run(["--prepare",input,race]));
        Expect(codes.Count(n => n == 0) == 1 && codes.Count(n => n == 4) == 7, "single writer");
        Expect(Directory.EnumerateFiles(folder).Count() == 3, "no partial files");
        if (File.Exists("examples/draft.json"))
            Expect(DraftBatch.Prepare(File.ReadAllText("examples/draft.json")).Length > 0, "packaged draft");
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--fixture"]) return RunFixture();
        try { RunTests(args); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static void RunTests(string[] args)
    {
        CheckDraftBatch();
        var q = new ReviewQueue();
        const string plan = """[{"action":"notepad"},{"action":"note","text":"hello"}]""";
        q.Load(plan);
        Expect(q.Position == 0 && q.Next?.Action == "notepad", "review before run");
        Reject(() => q.Advance(_ => throw new InvalidOperationException()));
        Expect(q.Position == 0, "failed step stays");
        q.Advance(_ => {});
        Expect(q.Next?.Text == "hello", "one step");
        q.Stop();
        Reject(() => q.Advance(_ => {}));
        foreach (var invalid in new[] { "null", "[null]", "[]", "{}",
            """[{"action":"post"}]""", """[{"action":"note","text":""}]""",
            """[{"action":"notepad","text":"file"}]""", """[{"action":"launch"}]""",
            """[{"action":"note","text":"a","text":"b"}]""",
            """[{"action":"calculator","args":"x"}]""", """[{"action":"reply","text":"\u202e"}]""",
            "[" + string.Join(",", Enumerable.Repeat("""{"action":"notepad"}""",9)) + "]" })
        {
            q.Load(plan);
            Reject(() => q.Load(invalid));
            Expect(q.Next == null, "atomic rejection");
        }
        foreach (var url in new[] { "http://example.org", "https://key@example.org", "file:///C:/x", "https://a.test/?t=1", "https://a.test/#hash" })
            Reject(() => Provider.Normalize(url));
        Expect(Provider.DefaultUrl == "https://bestapi.fugue.pro/v1", "default");
        var secret = Profile.Create(Provider.DefaultUrl, "a", "example-value", true);
        Expect(secret.Unlock() == "example-value" && !JsonSerializer.Serialize(secret).Contains("example-value"), "DPAPI");
        Reject(() => (secret with { Url = "https://bad.invalid" }).Unlock());
        Expect(Profile.Create(Provider.DefaultUrl,"a","sample",false).Encrypted == "", "session default");
        Expect(Path.IsPathFullyQualified(Desktop.LaunchInfo("notepad").FileName), "system app");
        Reject(() => Desktop.LaunchInfo("custom"));
        Reject(() => Desktop.Tile(null,null));
        Task.Run(Requests).GetAwaiter().GetResult();

        var app = new App();
        app.InitializeComponent();
        var w = new MainWindow(false);
        CheckPreviews(args.Contains("--check-compositor"));
        CheckActivity(w,args.Contains("--preview"));
        var settings = new Settings(secret, "example-value");
        settings.Endpoint.Text = "https://second.invalid";
        Expect(settings.Key == "" && settings.Model.Text == "", "clear key on switch");
        Expect(!w.Run.IsEnabled, "initial review");
        var draft = LogicalTreeHelper.GetChildren(w.QueuePanel).Cast<object>().Any();
        Expect(draft, "idle message");
        w.ShowExample("draft");
        Expect(w.Run.IsEnabled && w.Post.Text == "" && w.Reply.Text == "", "preview");
        Expect(MainWindow.Advice("See https://example.org", "").Contains("Move"),"main link");
        Expect(MainWindow.Advice("look here", "https://example.org").Contains("readers"), "missing reference");
        Expect(MainWindow.Advice("First reply", "https://example.org")=="", "reply ready");
        w.ApplyNext();
        Expect(w.Post.Text.Length > 5 && w.Reply.Text == "", "post only");
        w.ApplyNext();
        Expect(w.Reply.Text.Length > 5 && !w.Run.IsEnabled, "reply only");
        Expect(w.DraftAdvice.IsVisible || w.DraftAdvice.Visibility == Visibility.Visible, "placeholder warning");
        w.ShowExample("writing");
        w.Brief.Text = "Prepare a writing session and a checklist to review my launch post.";
        var demo = Path.GetFullPath("examples/launch.json");
        if (File.Exists(demo)) Expect(Plan.Parse(File.ReadAllText(demo)).Length == 5, "packaged example");
        Expect(w.Mode.Count == 2 && w.Generate.IsEnabled, "all enabled initially");
        w.ToggleDesktop();
        Expect(w.Mode.Status == "AI only" && !w.Run.IsEnabled && w.Generate.IsEnabled, "desktop disabled");
        w.ApplyNext();
        Expect(w.Count.Text.StartsWith("0 /"), "blocked step unchanged");
        w.ToggleAll();
        Expect(w.Mode.Count == 0 && !w.Generate.IsEnabled && !w.Run.IsEnabled, "pause both");
        var paused = new Settings(secret, "example-value", false);
        Expect(!paused.Fetch.IsEnabled, "pause model lookup");
        w.ShowExample("draft");
        var prior = w.Post.Text;
        w.ApplyNext();
        Expect(!w.Run.IsEnabled && w.Post.Text == prior, "paused draft");
        w.ToggleDesktop();
        Expect(w.Mode.Status == "Desktop only" && !w.Generate.IsEnabled && w.Run.IsEnabled, "offline mode");
        var report = w.CheckReport();
        Expect(report.Contains("Desktop only") && report.Contains("Local plan parser     Pass")
            && !report.Contains("example-value"), "self-test");
        w.ToggleAll();
        w.ToggleAll();
        Expect(w.Post.Text == prior && w.Mode.Count == 2, "resume waits for approval");
        w.ShowExample("writing");
        var area = (FrameworkElement)w.Content;
        area.Measure(new Size(1080,760));
        area.Arrange(new Rect(0,0,1080,760));
        area.UpdateLayout();
        if (args.Contains("--preview"))
        {
            Directory.CreateDirectory("dist");
            w.Brief.Text = "Help me put together a short demo of CueDesk for Windows.";
            w.Post.Text = "The build is still running. You could check it again, or keep a tiny live preview next to your editor.\n\nWe built CueDesk for Windows. Link in the first reply.";
            w.Reply.Text = "https://github.com/betech-labs/CueDesk\n\nMIT licensed. No API key needed for the offline tools.";
            w.Notes.Text = "Demo: pick a window, pin the preview, then press Esc to stop.";
            w.LoadPlan(File.ReadAllText("examples/preview.json"),PlanOrigin.Import);
            area.UpdateLayout();
            var bmp = new RenderTargetBitmap(1080,760,96,96,PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var ctx = visual.RenderOpen())
            {
                ctx.DrawRectangle(w.Background,null,new Rect(0,0,1080,760));
                ctx.DrawRectangle(new VisualBrush(area),null,new Rect(24,18,1032,724));
            }
            bmp.Render(visual);
            using var output = File.Create("dist/preview.png");
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            enc.Save(output);
            w.ShowExample("writing");
        }
        var activity = ActivityLog.Format(w.Session.Entries);
        Expect(!activity.Contains(w.Post.Text) && !activity.Contains(w.Brief.Text) &&
            !activity.Contains(w.Reply.Text) && !activity.Contains("example-value"), "private draft excluded from log");
        Expect(w.Markdown().Contains(w.Post.Text) && w.Markdown().Contains(w.Reply.Text), "export");
        w.ShowExample("writing");
        Expect(w.Run.IsEnabled, "writing plan");
        Console.WriteLine($"Passed {total} checks.");
    }
}
