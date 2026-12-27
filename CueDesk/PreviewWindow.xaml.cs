using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CueDesk;

public partial class PreviewWindow : Window
{
    readonly ActivityLog log;
    readonly PreviewSession session;
    readonly Func<WindowChoice[]> listWindows;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    internal bool Active => session.Active;
    bool sessionUnavailable;
    bool watchingSession;

    internal PreviewWindow(ActivityLog log, IPreviewDisplay display, Func<WindowChoice[]> listWindows)
    {
        this.log = log;
        this.listWindows = listWindows;
        session = new(display);
        InitializeComponent();
        Loaded += (_, _) => RefreshWindows();
        SourceInitialized += (_, _) =>
        {
            try
            {
                SystemEvents.SessionSwitch += SessionChanged;
                watchingSession = true;
            }
            catch (InvalidOperationException) { sessionUnavailable = true; }
            catch (ExternalException) { sessionUnavailable = true; }
        };
        timer.Tick += Tick;
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized) Stop();
            else Redraw();
        };
        DpiChanged += (_, _) => Redraw();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Stop(); };
        Closing += (_, _) => Stop();
        Closed += (_, _) =>
        {
            if (watchingSession) SystemEvents.SessionSwitch -= SessionChanged;
            timer.Stop();
            timer.Tick -= Tick;
            session.Dispose();
            SourceList.ItemsSource = null;
        };
    }

    void SessionChanged(object sender, SessionSwitchEventArgs args)
    {
        if (!Dispatcher.HasShutdownStarted) Dispatcher.InvokeAsync(Stop, DispatcherPriority.Send);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (Active) Stop();
            else Close();
            e.Handled = true;
        }
    }

    internal void RefreshWindows()
    {
        Stop();
        StartStop.IsEnabled = false;
        SourceList.ItemsSource = null;
        if (sessionUnavailable)
        {
            Failed("Windows session notifications are unavailable.");
            return;
        }
        try
        {
            var windows = listWindows();
            SourceList.ItemsSource = windows;
            SourceList.SelectedIndex = -1;
            Headline.Text = windows.Length == 0 ? "No windows available" : "Choose a window above";
            Hint.Text = windows.Length == 0 ? "Restore an unprotected app window, then choose Refresh." :
                "Only visible, unprotected windows can be shown.";
        }
        catch (Exception) { Failed("Windows could not list available windows."); }
    }

    void RefreshClick(object sender, RoutedEventArgs e) => RefreshWindows();
    void Choose(object sender, SelectionChangedEventArgs e)
    {
        StartStop.IsEnabled = SourceList.SelectedItem is WindowChoice || Active;
        if (!Active && SourceList.SelectedItem is WindowChoice)
        {
            Headline.Text = "Ready to preview";
            Hint.Text = "Only start if you have permission to view this window.";
        }
    }

    void StartStopClick(object sender, RoutedEventArgs e)
    {
        if (Active) { Stop(); return; }
        if (SourceList.SelectedItem is not WindowChoice source || !IsVisible || WindowState == WindowState.Minimized) return;
        try
        {
            session.Start(new WindowInteropHelper(this).Handle, source, Bounds());
            timer.Start();
            ShowMode(true);
            log.Add("Window preview started locally.", ActivityKind.Preview);
        }
        catch (InvalidDataException ex) { Failed(ex.Message); }
        catch (Exception) { Failed("Windows preview unavailable."); }
    }

    PreviewBounds Bounds()
    {
        var target = PresentationSource.FromVisual(Area)?.CompositionTarget ??
            throw new InvalidDataException("Preview area unavailable.");
        var origin = Area.TranslatePoint(new Point(), this);
        var transform = target.TransformToDevice;
        var a = transform.Transform(origin);
        var b = transform.Transform(origin + new Vector(Area.ActualWidth, Area.ActualHeight));
        return new((int)Math.Ceiling(a.X), (int)Math.Ceiling(a.Y),
            (int)Math.Floor(b.X), (int)Math.Floor(b.Y));
    }

    void ShowMode(bool live)
    {
        SourceList.IsEnabled = RefreshList.IsEnabled = !live;
        StartStop.Content = live ? "Stop · Esc" : "Start preview";
        StartStop.IsEnabled = live || SourceList.SelectedItem is WindowChoice;
        Empty.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        Indicator.Text = live ? "LIVE" : "LOCAL";
        Detail.Text = live ? "View only. Press Esc or minimize either window to stop."
            : "Read-only. Window titles and content stay on this PC.";
    }

    void Tick(object? sender, EventArgs args) => Redraw();
    void AreaChanged(object sender, SizeChangedEventArgs args) => Redraw();

    internal void Redraw()
    {
        if (!Active) return;
        try { session.Refresh(Bounds()); }
        catch (InvalidDataException ex) { Failed(ex.Message); }
        catch (Exception) { Failed("Windows preview unavailable."); }
    }

    void Failed(string reason)
    {
        Stop();
        SourceList.SelectedIndex = -1;
        Headline.Text = "Preview unavailable";
        Hint.Text = reason;
        log.Add("Preview unavailable. Selection cleared.", ActivityKind.Warning);
    }

    internal void Stop()
    {
        bool wasLive = timer.IsEnabled;
        timer.Stop();
        session.Dispose();
        if (!wasLive) return;
        ShowMode(false);
        SourceList.SelectedIndex = -1;
        Headline.Text = "Preview stopped";
        Hint.Text = "Select a window to start a new preview.";
        log.Add("Window preview stopped.", ActivityKind.Preview);
    }
}
