using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace CueDesk;

public sealed record WindowChoice(IntPtr Handle, int Pid, string Caption)
{
    public override string ToString() => Caption;
}

internal static class Desktop
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint action, uint param, out Rect rect, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after,
        int x, int y, int width, int height, uint flags);

    public static WindowChoice[] Windows()
    {
        var choices = new List<WindowChoice>();
        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                try
                {
                    if (proc.Id == Environment.ProcessId) continue;
                    var h = proc.MainWindowHandle;
                    if (h != IntPtr.Zero && IsWindowVisible(h) && proc.MainWindowTitle.Length > 0)
                        choices.Add(new(h, proc.Id, proc.MainWindowTitle));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return choices.OrderBy(w => w.Caption).ToArray();
    }

    static Rect Check(WindowChoice w)
    {
        GetWindowThreadProcessId(w.Handle, out var pid);
        if (pid != w.Pid || !IsWindowVisible(w.Handle) || !GetWindowRect(w.Handle, out var r))
            throw new InvalidDataException("A window changed. Refresh the window list.");
        if (IsIconic(w.Handle) || IsZoomed(w.Handle))
            throw new InvalidDataException("Restore both windows to normal size first.");
        return r;
    }

    static void Move(WindowChoice w, Rect r)
    {
        Check(w);
        if (!SetWindowPos(w.Handle, IntPtr.Zero, r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top, 0x14))
            throw new InvalidDataException("Windows refused this layout.");
    }

    public static Action Tile(WindowChoice? left, WindowChoice? right)
    {
        if (left == null || right == null || left.Handle == right.Handle)
            throw new InvalidDataException("Select two different windows.");
        var a = Check(left);
        var b = Check(right);
        if (!SystemParametersInfoW(48, 0, out var screen, 0))
            throw new InvalidDataException("Could not read the primary work area.");
        int mid = (screen.Left + screen.Right)/2;
        Move(left, screen with { Right = mid });
        try { Move(right, screen with { Left = mid }); }
        catch { Move(left, a); throw; }
        return () => { Move(left, a); Move(right, b); };
    }

    public static ProcessStartInfo LaunchInfo(string action)
    {
        var file = action switch
        {
            "calculator" => Path.Combine(Environment.SystemDirectory, "calc.exe"),
            "notepad" => Path.Combine(Environment.SystemDirectory, "notepad.exe"),
            "pictures" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "documents" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            _ => throw new InvalidDataException("Unsupported action.")
        };
        if (string.IsNullOrWhiteSpace(file)) throw new InvalidDataException("Windows could not locate that folder.");
        return new(file) { UseShellExecute = action is "pictures" or "documents" };
    }
}
