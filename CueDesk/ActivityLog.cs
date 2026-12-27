using System.Collections.ObjectModel;
using System.Globalization;

namespace CueDesk;

internal enum ActivityKind { State, Step, Check, Warning, Preview }

internal enum PlanOrigin { Example, Import, Model }

// Only application-defined messages. Never forward form input, window titles or exception text.
internal sealed record ActivityEntry(long Number, DateTimeOffset At, ActivityKind Kind, string Message)
{
    public string Time => At.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    public override string ToString() => $"{At:O}  {Kind,-8}  {Message}";
}

internal sealed class ActivityLog
{
    internal const int Capacity = 3000;
    readonly ObservableCollection<ActivityEntry> entries = [];
    public ReadOnlyObservableCollection<ActivityEntry> Entries { get; }
    long sequence;
    public ActivityLog() => Entries = new(entries);
    public void Add(string message, ActivityKind kind = ActivityKind.State)
    {
        if (entries.Count == Capacity) entries.RemoveAt(0);
        entries.Add(new(++sequence, DateTimeOffset.Now, kind, message));
    }
    public void Clear() => entries.Clear();
    public static string Format(IEnumerable<ActivityEntry> rows) =>
        string.Join(Environment.NewLine, rows.OrderBy(entry => entry.Number));
}
