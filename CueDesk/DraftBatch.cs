using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CueDesk;

// Plain text in, plain data out. This path cannot access the desktop, provider or clipboard.
internal static class DraftBatch
{
    internal const string Placeholder = "[Paste your tracked link here]";
    internal const int Success = 0, Usage = 2, BadInput = 3, Conflict = 4, Storage = 5;

    static readonly Regex Link = new(@"(?i)(?:[a-z][a-z0-9+.-]*://|www\.|(?:[\p{L}\d-]+\.)+[\p{L}]{2,}\b)",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
    static readonly Regex Reference = new(@"(?i)(?:\b(?:first|1st)\s+(?:repl(?:y|ies)|comment)\b|首评|第一条(?:评论|回复))",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    public static string Advice(string post, string reply)
    {
        if (post.Contains(Placeholder) || reply.Contains(Placeholder))
            return "Replace the placeholder with your Yesir short link.";
        if (Link.IsMatch(post)) return "X tip · Move the link to the first reply.";
        if (Link.IsMatch(reply) && !Reference.IsMatch(post))
            return "X tip · Tell readers the link is in the first reply.";
        return "";
    }

    internal static byte[] Prepare(string source)
    {
        string? post = null, reply = null;
        var notes = new List<string>();
        foreach (var step in Plan.Parse(source))
        {
            var text = step.Text?.Trim() ?? "";
            if (text.Contains(Placeholder)) throw new InvalidDataException();
            switch (step.Action)
            {
                case "post" when post == null: post = text; break;
                case "reply" when reply == null: reply = text; break;
                case "note": notes.Add(text); break;
                default: throw new InvalidDataException("Only one post, one optional reply and notes are allowed.");
            }
        }
        if (post == null || Advice(post, reply ?? "").Length != 0) throw new InvalidDataException();
        var linkPresent = reply != null && Link.IsMatch(reply);
        if (Reference.IsMatch(post) && reply == null) throw new InvalidDataException();
        if (linkPresent)
        {
            var firstLine = reply!.Split(['\r', '\n'], 2)[0].Trim();
            if (!Uri.TryCreate(firstLine, UriKind.Absolute, out var target) ||
                !firstLine.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                firstLine.Any(char.IsWhiteSpace) || firstLine.Contains('\\') ||
                target.UserInfo.Length > 0 || target.HostNameType != UriHostNameType.Dns ||
                !target.Host.Contains('.') || !target.IsDefaultPort ||
                Link.IsMatch(reply[firstLine.Length..]))
                throw new InvalidDataException("Expected one HTTPS link on its own first line.");
        }
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1, state = "draft_ready", post, firstReply = reply, notes
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    static string LocalFile(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith(@"\\") || name.StartsWith("//"))
            throw new ArgumentException();
        var path = Path.GetFullPath(name);
        if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(@"\\") || path.AsSpan(2).Contains(':')
            || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new ArgumentException();
        return path;
    }

    public static int Run(string[] args)
    {
        if (args is not ["--prepare", var source, var destination]) return Usage;
        string? temp = null;
        try
        {
            var input = LocalFile(source);
            var output = LocalFile(destination);
            if (File.Exists(output) || Directory.Exists(output)) return Conflict;
            byte[] data;
            using (var stream = File.OpenRead(input))
            {
                if (stream.Length is < 1 or > 256000) return BadInput;
                var bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
                data = Prepare(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset));
            }
            // The consumer only sees the final filename after the complete file is closed.
            var staging = Path.Combine(Path.GetDirectoryName(output)!, Path.GetRandomFileName());
            using (var writer = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temp = staging;
                writer.Write(data);
                writer.Flush(true);
            }
            try { File.Move(temp, output, false); }
            catch (IOException) when (File.Exists(output)) { return Conflict; }
            temp = null;
            return Success;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or DecoderFallbackException
            or InvalidOperationException) { return BadInput; }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return Usage; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or System.Security.SecurityException) { return Storage; }
        finally
        {
            if (temp != null)
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
