using System.Text.Json;

namespace CopyBara;

/// <summary>Where along the bottom of which screen, in pixels.</summary>
public record Settings(int? Right = null, int? Bottom = null);

public record SentNote(string Kind, byte[] Contents, string From, string? Name = null, string? Description = null, string[]? Tags = null, DateOnly? UseBy = null);

/// <summary>Everything is in one folder of your own. Nothing leaves the computer.</summary>
public class Storage
{
    static readonly Type[] Types = [typeof(Kept), typeof(SentNoteKept), typeof(Named), typeof(Copied), typeof(Described), typeof(Tagged), typeof(UseBySet), typeof(LocationCopied), typeof(ThrownAway), typeof(TakenBack)];
    readonly string folder;
    string EventsFile => Path.Combine(folder, "events.jsonl");
    string SettingsFile => Path.Combine(folder, "settings.json");
    string Contents(Guid id) => Path.Combine(folder, "things", id.ToString("N"));
    // A single ending each: Sweep finds a note's files by their name without it.
    string NameFile(Guid id) => Contents(id) + ".name";
    string DescriptionFile(Guid id) => Contents(id) + ".description";
    string TagsFile(Guid id) => Contents(id) + ".tags";
    string PictureFile(Guid id) => Contents(id) + ".png";

    public Storage(string folder)
    {
        this.folder = folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(Path.Combine(folder, "things"));
        Directory.CreateDirectory(Inbox);
        if (!OperatingSystem.IsWindows()) // only you can read it
            foreach (var d in new[] { folder, Path.Combine(folder, "things"), Inbox })
                File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public List<Event> Load()
    {
        var events = new List<Event>();
        if (!File.Exists(EventsFile)) return events;
        foreach (var line in File.ReadLines(EventsFile))
        {
            var cut = line.IndexOf(' ');
            if (cut < 0 || Types.FirstOrDefault(t => t.Name == line[..cut]) is not { } type) continue;
            try { events.Add((Event)JsonSerializer.Deserialize(line[(cut + 1)..], type)!); }
            catch (JsonException) { /* half a line, from a power cut */ }
        }
        return events;
    }

    public void Append(Event e) => File.AppendAllText(EventsFile, $"{e.GetType().Name} {JsonSerializer.Serialize(e, e.GetType())}\n");

    public void Put(Guid id, string kind, byte[] contents) => File.WriteAllBytes(kind == Pile.Picture ? PictureFile(id) : Contents(id), contents);
    public byte[]? Get(Guid id) => LocationOf(id) is { } file ? File.ReadAllBytes(file) : null;
    /// <summary>The file with what you kept.</summary>
    public string? LocationOf(Guid id) => new[] { PictureFile(id), Contents(id) }.FirstOrDefault(File.Exists);

    /// <summary>Until 0.2.0 a picture was kept without an ending, and then other programs don't know it's a picture.</summary>
    public void GivePicturesTheirEnding(IEnumerable<Guid> pictures)
    {
        foreach (var id in pictures)
            if (File.Exists(Contents(id)) && !File.Exists(PictureFile(id))) File.Move(Contents(id), PictureFile(id));
    }

    // ---- Notes other programs sent, waiting to be put on the pile
    public string Inbox => Path.Combine(folder, "inbox");

    /// <summary>Whole or not at all: the app never sees half a note.</summary>
    public void Send(Guid id, SentNote note)
    {
        var file = Path.Combine(Inbox, id.ToString("N"));
        File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(note));
        File.Move(file, file + ".json");
    }

    public List<(Guid Id, SentNote Note)> Sent()
    {
        var notes = new List<(Guid, SentNote)>();
        foreach (var file in new DirectoryInfo(Inbox).GetFiles("*.json").OrderBy(f => f.LastWriteTimeUtc))
            try { if (Guid.TryParse(Path.GetFileNameWithoutExtension(file.Name), out var id) && JsonSerializer.Deserialize<SentNote>(File.ReadAllBytes(file.FullName)) is { Contents: not null, Kind: Pile.Text or Pile.Picture } note) notes.Add((id, note)); }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { /* not one of ours */ }
        return notes;
    }

    public void Taken(Guid id) => File.Delete(Path.Combine(Inbox, id.ToString("N") + ".json"));

    public string? NameOf(Guid id) => Read(NameFile(id));
    public void SetName(Guid id, string name) => Write(NameFile(id), name);
    public string? DescriptionOf(Guid id) => Read(DescriptionFile(id));
    public void SetDescription(Guid id, string description) => Write(DescriptionFile(id), description);
    public string[] TagsOf(Guid id) => Read(TagsFile(id))?.Split('\n') ?? [];
    public void SetTags(Guid id, string[] tags) => Write(TagsFile(id), string.Join('\n', tags));
    static string? Read(string file) => File.Exists(file) ? File.ReadAllText(file) : null;
    static void Write(string file, string text) { if (text == "") File.Delete(file); else File.WriteAllText(file, text); }

    /// <summary>Deletes the contents of everything that is no longer on the pile, except the one that can still come back.</summary>
    public void Sweep(IEnumerable<Guid> keep)
    {
        var names = keep.Select(id => id.ToString("N")).ToHashSet();
        foreach (var file in Directory.GetFiles(Path.Combine(folder, "things")))
            if (!names.Contains(Path.GetFileNameWithoutExtension(file))) File.Delete(file);
    }

    public Settings LoadSettings()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(Settings s) => File.WriteAllText(SettingsFile, JsonSerializer.Serialize(s));
}
