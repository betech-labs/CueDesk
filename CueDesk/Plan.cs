using System.Text.Json;
using System.Text.Json.Serialization;

namespace CueDesk;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Step(string Action, string? Text = null)
{
    public string Label => Action switch
    {
        "note" => "Add to scratchpad",
        "post" => "Main post",
        "reply" => "First reply",
        "calculator" => "Open Calculator",
        "notepad" => "Open Notepad",
        "pictures" => "Open Pictures",
        "documents" => "Open Documents",
        "tile" => "Tile the two windows selected below",
        _ => throw new InvalidDataException("Unknown desktop action.")
    };

    public void Check()
    {
        _ = Label;
        if (Action is "post" or "reply" or "note")
        {
            if (string.IsNullOrWhiteSpace(Text) || Text.Length > 5000 ||
                Text.Any(ch => char.IsControl(ch) && ch is not ('\r' or '\n' or '\t')
                    || ch is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069'))
                throw new InvalidDataException("Invalid draft text.");
        }
        else if (Text != null) throw new InvalidDataException("Desktop actions take no parameters.");
    }
}

public static class Plan
{
    public const string Instructions = """
        Return ONLY a JSON array of 1 to 8 steps, each with an "action".
        The allowed actions without arguments are calculator, notepad, pictures, documents,
        tile (arrange two windows the user will choose locally).
        Actions note, post, reply require "text" of at most 5000 characters.
        A note goes to a local scratchpad. For an X draft create one post and one reply,
        put links only in the reply and refer to the first reply in the post.
        Never invent URLs, results or testimonials. Match the requested language.
        You cannot post, click, type or run code. Explain unsupported requests in a note.
        Example: [{"action":"notepad"},{"action":"note","text":"Draft a brief."}]
        """;

    public static Step[] Parse(string raw)
    {
        if (raw.Length > 64000) throw new InvalidDataException("Plan is too large.");
        using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 4 });
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
            var names = new HashSet<string>();
            foreach (var property in entry.EnumerateObject())
                if (!names.Add(property.Name) || property.Name is not ("action" or "text"))
                    throw new InvalidDataException("Unknown or repeated field.");
        }
        var steps = JsonSerializer.Deserialize<Step[]>(raw,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                MaxDepth = 4 });
        if (steps is not { Length: >= 1 and <= 8 })
            throw new InvalidDataException("Expected 1–8 steps.");
        foreach (var step in steps)
        {
            if (step == null) throw new InvalidDataException("Missing step.");
            step.Check();
        }
        return steps;
    }
}

public sealed class ReviewQueue
{
    public Step[] Steps { get; private set; } = [];
    public int Position { get; private set; }
    public Step? Next => Position < Steps.Length ? Steps[Position] : null;

    public void Load(string json)
    {
        Stop();
        Steps = Plan.Parse(json);
    }

    public void Stop() { Steps = []; Position = 0; }

    public void Advance(Action<Step> execute)
    {
        var item = Next ?? throw new InvalidOperationException("No pending step.");
        item.Check();
        execute(item);
        Position++;
    }
}
