using System.Text;
using SkiaSharp;

namespace CopyBara;

/// <summary>"copybara send": another program puts a note on the pile, whether CopyBara is open or not. It can't read the pile.</summary>
public static class Send
{
    const string Help = """
        Put a note on the CopyBara pile. It shows up at once, or the next time CopyBara opens.
          copybara send <file>      a text or a picture; - reads a text from standard input
            --from "EVE"            who sends it (shown on the note)
            --name "A name"
            --description "What it's for"
            --tags "eve, linkedin"
            --use-by 2027-01-05     or "5 Jan"
            --folder <somewhere>    another pile, for trying things out
        """;
    const int Most = 20_000_000;

    public static int Run(string[] args, string folder, bool open)
    {
        if (args.Contains("--help")) { Console.WriteLine(Help); return 0; }
        try
        {
            var (note, no) = Read(args, From, DateOnly.FromDateTime(DateTime.Now));
            if (note is null) { Console.Error.WriteLine(no); return 1; }
            new Storage(folder).Send(Guid.NewGuid(), note);
            Console.WriteLine(open ? "Sent to CopyBara." : "Sent. CopyBara isn't open, so it'll be there next time.");
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("Couldn't send that: " + e.Message); return 1; }
    }

    static byte[] From(string file)
    {
        if (file != "-") return File.ReadAllBytes(file);
        using var all = new MemoryStream();
        Console.OpenStandardInput().CopyTo(all);
        return all.ToArray();
    }

    public static (SentNote? Note, string? Refusal) Read(string[] args, Func<string, byte[]> file, DateOnly today)
    {
        string[] known = ["--from", "--name", "--description", "--tags", "--use-by", "--folder"];
        var said = new Dictionary<string, string>();
        string? what = null;
        for (var i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) { if (what is not null) return (null, "One note at a time. " + Help); what = args[i]; continue; }
            if (!known.Contains(args[i])) return (null, $"I don't know {args[i]}.");
            if (i + 1 == args.Length) return (null, $"{args[i]} needs something after it.");
            said[args[i]] = args[++i];
        }
        if (what is null) return (null, "Say what to send. " + Help);
        string? Said(string option, int most) => said.GetValueOrDefault(option)?.ReplaceLineEndings(" ").Trim() is { Length: > 0 } s ? s[..Math.Min(s.Length, most)] : null;
        DateOnly? useBy = null;
        if (Said("--use-by", 40) is { } date && (useBy = Pile.Date(date, today)) is null) return (null, $"I can't read that date: {date}. Write it like 2027-01-05 or 5 Jan.");

        var contents = file(what);
        if (contents.Length > Most) return (null, "That's too big for the pile.");
        var (kind, kept) = Kind(contents);
        if (kind is null) return (null, "That's neither text nor a picture.");
        if (kept.Length == 0) return (null, "There's nothing to keep.");
        return (new(kind, kept, Said("--from", 40) ?? "another program", Said("--name", 80), Said("--description", 300), Pile.Tags(Said("--tags", 200) ?? ""), useBy), null);
    }

    static (string? Kind, byte[] Contents) Kind(byte[] contents)
    {
        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(contents);
            // The file's last line break isn't part of the note.
            if (!text.Contains('\0')) return (Pile.Text, text.Trim() == "" ? [] : Encoding.UTF8.GetBytes(text.TrimStart('\uFEFF').TrimEnd('\r', '\n')));
        }
        catch (DecoderFallbackException) { }
        using var stream = new SKMemoryStream(contents);
        using var codec = SKCodec.Create(stream);
        using var picture = codec is null ? null : SKBitmap.Decode(codec);
        if (picture is null) return (null, []);
        using var png = picture.Encode(SKEncodedImageFormat.Png, 100);
        return (Pile.Picture, png.ToArray());
    }
}
