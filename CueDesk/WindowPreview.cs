using System.Runtime.InteropServices;

namespace CueDesk;

internal readonly record struct PreviewBounds(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    internal PreviewBounds Fit(int width, int height)
    {
        if (width <= 0 || height <= 0 || Width <= 0 || Height <= 0)
            throw new InvalidDataException("Preview area unavailable.");
        double scale = Math.Min((double)Width / width, (double)Height / height);
        int w = Math.Clamp((int)Math.Round(width * scale), 1, Width);
        int h = Math.Clamp((int)Math.Round(height * scale), 1, Height);
        int x = Left + (Width - w) / 2, y = Top + (Height - h) / 2;
        return new(x, y, x + w, y + h);
    }
}

internal enum PreviewAccess { Unavailable, Protected, Allowed }

internal interface IPreviewDisplay
{
    PreviewAccess Check(WindowChoice source);
    IntPtr Register(IntPtr destination, WindowChoice source);
    (int Width, int Height) Size(IntPtr thumbnail);
    void Show(IntPtr thumbnail, PreviewBounds area);
    void Remove(IntPtr thumbnail);
}

// This object belongs to a single explicit selection. A failed check ends the
// session. It never picks a substitute window or retries a protected source.
internal sealed class PreviewSession(IPreviewDisplay display) : IDisposable
{
    IntPtr thumbnail;
    WindowChoice? selection;
    PreviewBounds? lastBounds;
    internal bool Active => thumbnail != IntPtr.Zero;

    internal void Start(IntPtr destination, WindowChoice source, PreviewBounds area)
    {
        Dispose();
        if (destination == IntPtr.Zero || source.Handle == IntPtr.Zero || source.Handle == destination)
            throw new InvalidDataException("Choose a different window.");
        RequireAccess(source);
        thumbnail = display.Register(destination, source);
        if (!Active) throw new InvalidDataException("Windows could not start this preview.");
        selection = source;
        Refresh(area);
    }

    void RequireAccess(WindowChoice window)
    {
        var access = display.Check(window);
        if (access != PreviewAccess.Allowed)
            throw new InvalidDataException(access == PreviewAccess.Protected
                ? "This window is protected. Choose another window."
                : "Window unavailable. Restore it, refresh the list and select again.");
    }

    internal void Refresh(PreviewBounds area)
    {
        if (!Active || selection == null) return;
        try
        {
            RequireAccess(selection);
            var size = display.Size(thumbnail);
            var fitted = area.Fit(size.Width, size.Height);
            if (lastBounds == fitted) return;
            display.Show(thumbnail, fitted);
            lastBounds = fitted;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        var previous = thumbnail;
        thumbnail = IntPtr.Zero;
        selection = null;
        lastBounds = null;
        if (previous != IntPtr.Zero) display.Remove(previous);
    }
}

// Windows composites a read-only thumbnail into the preview HWND. There is no
// pixel buffer, file, remote transport, input forwarding or alternate renderer.
internal sealed class WindowsPreviewDisplay : IPreviewDisplay
{
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct Properties
    {
        public uint Flags;
        public NativeRect Destination, Source;
        public byte Opacity;
        public int Visible, ClientOnly;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct NativeSize { public int Width, Height; }

    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int length);
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out NativeSize size);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref Properties properties);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumbnail);

    public PreviewAccess Check(WindowChoice source)
    {
        const int cloaked = 14;
        var h = source.Handle;
        if (GetWindowThreadProcessId(h, out var pid) == 0 || pid != source.Pid ||
            !IsWindowVisible(h) || IsIconic(h) ||
            DwmGetWindowAttribute(h, cloaked, out int hidden, sizeof(int)) != 0 || hidden != 0 ||
            !GetWindowDisplayAffinity(h, out uint affinity))
            return PreviewAccess.Unavailable;
        return affinity == 0 ? PreviewAccess.Allowed : PreviewAccess.Protected;
    }

    public IntPtr Register(IntPtr destination, WindowChoice source)
    {
        // Verify again immediately before registration, even for a previously listed window.
        if (Check(source) != PreviewAccess.Allowed ||
            DwmRegisterThumbnail(destination, source.Handle, out var handle) != 0)
            throw new InvalidDataException("Windows declined this preview.");
        return handle;
    }

    public (int Width, int Height) Size(IntPtr thumbnail)
    {
        if (DwmQueryThumbnailSourceSize(thumbnail, out var size) != 0)
            throw new InvalidDataException("Preview stopped. Check the source window.");
        return (size.Width, size.Height);
    }

    public void Show(IntPtr thumbnail, PreviewBounds area)
    {
        const uint destination = 1, visible = 8;
        var properties = new Properties
        {
            Flags = destination | visible, Visible = 1,
            Destination = new NativeRect { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom }
        };
        if (DwmUpdateThumbnailProperties(thumbnail, ref properties) != 0)
            throw new InvalidDataException("Windows could not display this preview.");
    }

    public void Remove(IntPtr thumbnail) => DwmUnregisterThumbnail(thumbnail);
}
