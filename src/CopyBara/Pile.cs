using System.Globalization;

namespace CopyBara;

// What happened to the pile. No event holds what you kept: that is in a file of its own, so throwing it away really removes it.
public abstract record Event(Guid Id, DateTimeOffset At);
public record Kept(Guid Id, string Kind, DateTimeOffset At) : Event(Id, At);
public record SentNoteKept(Guid Id, string Kind, string From, DateOnly? UseBy, DateTimeOffset At) : Event(Id, At);
public record Named(Guid Id, DateTimeOffset At) : Event(Id, At);
public record Copied(Guid Id, DateTimeOffset At) : Event(Id, At);
public record Described(Guid Id, DateTimeOffset At) : Event(Id, At);
public record Tagged(Guid Id, DateTimeOffset At) : Event(Id, At);
public record UseBySet(Guid Id, DateOnly? UseBy, DateTimeOffset At) : Event(Id, At);
public record LocationCopied(Guid Id, DateTimeOffset At) : Event(Id, At);
public record ThrownAway(Guid Id, DateTimeOffset At) : Event(Id, At);
public record TakenBack(Guid Id, DateTimeOffset At) : Event(Id, At);

/// <summary>SameAs: a thing with the very same contents, if there is one.</summary>
public record Keep(Guid Id, string Kind, Guid? SameAs = null);
/// <summary>A note another program on this computer sent.</summary>
public record KeepSentNote(Guid Id, string Kind, string From, DateOnly? UseBy = null, Guid? SameAs = null);
public record Name(Guid Id);
public record Copy(Guid Id);
public record Describe(Guid Id);
public record Tag(Guid Id);
/// <summary>No date: it can be used whenever.</summary>
public record SetUseBy(Guid Id, DateOnly? UseBy);
public record CopyLocation(Guid Id);
public record ThrowAway(Guid Id);
public record TakeBack(Guid Id);

public record Decision(Event? Event, string? Refusal = null);
public record Row(Guid Id, string Kind, DateTimeOffset KeptAt, DateTimeOffset? CopiedAt, DateOnly? UseBy = null, string? From = null)
{
    /// <summary>The date itself is still fine.</summary>
    public bool Passed(DateOnly today) => UseBy < today;
}

public static class Pile
{
    public const string Text = "text", Picture = "picture";

    public static Decision Decide(IReadOnlyList<Event> history, object command, DateTimeOffset now)
    {
        var there = Project(history).ToDictionary(r => r.Id, r => r.Kind);
        return command switch
        {
            Keep k when k.SameAs is { } same && there.ContainsKey(same) => new(null, "That one is already on the pile."),
            Keep k => new(new Kept(k.Id, k.Kind, now)),
            KeepSentNote k when history.Any(e => e.Id == k.Id) || k.SameAs is { } same && there.ContainsKey(same) => new(null, "That one is already on the pile."),
            KeepSentNote k => new(new SentNoteKept(k.Id, k.Kind, k.From, k.UseBy, now)),
            Name n when there.ContainsKey(n.Id) => new(new Named(n.Id, now)),
            Copy c when there.ContainsKey(c.Id) => new(new Copied(c.Id, now)),
            Describe d when there.ContainsKey(d.Id) => new(new Described(d.Id, now)),
            Tag g when there.ContainsKey(g.Id) => new(new Tagged(g.Id, now)),
            SetUseBy u when there.ContainsKey(u.Id) => new(new UseBySet(u.Id, u.UseBy, now)),
            CopyLocation l when there.TryGetValue(l.Id, out var kind) => kind == Picture ? new(new LocationCopied(l.Id, now)) : new(null, "Only pictures have a location."),
            ThrowAway t when there.ContainsKey(t.Id) => new(new ThrownAway(t.Id, now)),
            TakeBack t when LastThrown(history) == t.Id => new(new TakenBack(t.Id, now)),
            _ => new(null, "That one is gone."),
        };
    }

    /// <summary>The pile, newest on top.</summary>
    public static List<Row> Project(IEnumerable<Event> history)
    {
        var rows = new Dictionary<Guid, Row>();
        var thrown = new Dictionary<Guid, Row>();
        foreach (var e in history)
            switch (e)
            {
                case Kept k: rows[k.Id] = new(k.Id, k.Kind, k.At, null); break;
                case SentNoteKept k: rows[k.Id] = new(k.Id, k.Kind, k.At, null, k.UseBy, k.From); break;
                case Copied c when rows.TryGetValue(c.Id, out var row): rows[c.Id] = row with { CopiedAt = c.At }; break;
                case UseBySet u when rows.TryGetValue(u.Id, out var row): rows[u.Id] = row with { UseBy = u.UseBy }; break;
                case ThrownAway when rows.Remove(e.Id, out var row): thrown[e.Id] = row; break;
                case TakenBack when thrown.Remove(e.Id, out var row): rows[e.Id] = row; break;
            }
        return [.. rows.Values.OrderByDescending(r => r.KeptAt)];
    }

    /// <summary>Tags as you write them, with commas or #, become a list without doubles.</summary>
    public static string[] Tags(string written) =>
        [.. written.Split([',', '#', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>"2027-01-05", "5 Jan 2027", or "5 Jan" for the next one. Null when it isn't a date.</summary>
    public static DateOnly? Date(string written, DateOnly today)
    {
        static DateOnly? Read(string s) => DateOnly.TryParseExact(s, ["yyyy-M-d", "d MMM yyyy", "d MMMM yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d) ? d : null;
        return Read(written) ?? (Read($"{written} {today.Year}") is { } d && d >= today ? d : Read($"{written} {today.Year + 1}"));
    }

    public static bool Finds(string word, string? name, string? text, string? description, string[] tags) =>
        new[] { name, text, description }.Concat(tags.Select(t => "#" + t)).Any(s => s?.Contains(word, StringComparison.CurrentCultureIgnoreCase) == true);

    /// <summary>Only the last thing thrown away can come back, and only until you do something else. A note that arrives by itself doesn't count.</summary>
    public static Guid? LastThrown(IReadOnlyList<Event> history) => history.LastOrDefault(e => e is not SentNoteKept) is ThrownAway t ? t.Id : null;
}
