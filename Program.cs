using System.Text.Json;

try
{
    if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--summary")
        throw new ArgumentException("Usage: dotnet App.dll input.json [--summary]");
    string path = Path.GetFullPath(args[0]);
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    var options = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    object report = Analyze(data.RootElement);
    if (args.Length == 2)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string line in Summary(JsonSerializer.SerializeToElement(report, options)))
            Console.WriteLine(line);
    }
    else
    {
        Console.WriteLine(JsonSerializer.Serialize(report, options));
    }
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static object Analyze(JsonElement input)
{
    var drawings = new Dictionary<string, Drawing>(StringComparer.Ordinal);
    foreach (JsonElement row in input.GetProperty("drawings").EnumerateArray())
    {
        string id = RequiredText(row, "id");
        long revision = ReadRevision(row, "revision");
        string? holder = row.TryGetProperty("initialHolder", out JsonElement initialHolder)
            && initialHolder.ValueKind != JsonValueKind.Null ? RequiredText(row, "initialHolder") : null;
        if (!drawings.TryAdd(id, new Drawing(revision) { Holder = holder }))
            throw new ArgumentException($"Duplicate drawing: {id}.");
    }

    var findings = new List<object>();
    int eventNumber = 0;
    foreach (JsonElement row in input.GetProperty("events").EnumerateArray())
    {
        eventNumber++;
        string id = RequiredText(row, "drawing");
        string editor = RequiredText(row, "editor");
        string action = RequiredText(row, "action");
        long? revision = action is "claim" or "checkIn" ? ReadRevision(row, "baseRevision") : null;
        long? next = action == "checkIn" ? ReadRevision(row, "nextRevision") : null;
        if (action is not ("claim" or "release" or "checkIn"))
            throw new ArgumentException($"Unsupported action at event {eventNumber}: {action}.");
        if (!drawings.TryGetValue(id, out Drawing? drawing))
        {
            findings.Add(new { Event = eventNumber, Drawing = id, Editor = editor, Action = action,
                Code = "unknown-drawing", Detail = "Drawing is missing from the initial revision list." });
            continue;
        }

        var (code, detail) = Apply(drawing, action, editor, revision, next);
        if (code is not null)
            findings.Add(new { Event = eventNumber, Drawing = id, Editor = editor, Action = action,
                Code = code, Detail = detail });
    }
    return new { Events = eventNumber, Findings = findings,
        Drawings = drawings.Select(item => new { Id = item.Key, item.Value.Revision, item.Value.Holder }).ToArray() };
}

static long ReadRevision(JsonElement row, string property)
{
    JsonElement value = row.GetProperty(property);
    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long revision) || revision < 0)
        throw new ArgumentException($"{property} must be a nonnegative 64-bit integer.");
    return revision;
}

static (string? Code, string? Detail) Apply(Drawing drawing, string action, string editor, long? revision, long? next)
{
    if (action == "claim")
    {
        if (drawing.Holder is not null)
            return ("lock-already-held", $"Lock is already held by {drawing.Holder}.");
        if (revision != drawing.Revision)
            return ("stale-base", $"Claimed revision {revision}; current revision is {drawing.Revision}.");
        drawing.Holder = editor;
        return (null, null);
    }
    if (drawing.Holder is null)
        return ("no-lock", "No editor holds a lock.");
    if (drawing.Holder != editor)
        return ("wrong-lock-holder", $"Lock is held by {drawing.Holder}.");
    if (action == "checkIn")
    {
        if (revision != drawing.Revision)
            return ("stale-base", $"Submitted revision {revision}; current revision is {drawing.Revision}.");
        if (drawing.Revision == long.MaxValue)
            return ("invalid-next-revision", "The revision has reached the largest supported value.");
        long expected = drawing.Revision + 1;
        if (next is not long submitted || submitted != expected)
            return ("invalid-next-revision", $"Expected next revision {expected}.");
        drawing.Revision = submitted;
    }
    drawing.Holder = null;
    return (null, null);
}

static IEnumerable<string> Summary(JsonElement report)
{
    JsonElement findings = report.GetProperty("findings");
    yield return $"{report.GetProperty("events")} events | {findings.GetArrayLength()} flagged";
    foreach (JsonElement row in findings.EnumerateArray())
    {
        yield return $"#{row.GetProperty("event")} {row.GetProperty("drawing")} | {row.GetProperty("editor")} | {row.GetProperty("action")}";
        yield return $"  {row.GetProperty("detail")}";
    }
    foreach (JsonElement row in report.GetProperty("drawings").EnumerateArray())
    {
        string holder = row.GetProperty("holder").GetString() ?? "unlocked";
        yield return $"{row.GetProperty("id")} | revision {row.GetProperty("revision")} | {holder}";
    }
}

sealed class Drawing(long revision)
{
    public long Revision { get; set; } = revision;
    public string? Holder { get; set; }
}
