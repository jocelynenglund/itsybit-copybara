using System.Text;
using CopyBara;
using Xunit;

/// <summary>The scenarios of "CopyBara · plan: Send to the pile" in Event Book.</summary>
public class SendTests
{
    static readonly DateTimeOffset T = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);
    static readonly DateOnly Today = new(2026, 12, 31), Jan1 = new(2027, 1, 1);
    static readonly Guid N1 = Guid.NewGuid(), N2 = Guid.NewGuid();
    static (SentNote? Note, string? Refusal) Send(string contents, params string[] args) => CopyBara.Send.Read(["send", .. args], _ => Encoding.UTF8.GetBytes(contents), Today);

    [Fact]
    public void A_text_is_sent_to_the_pile()
    {
        var (note, no) = Send("Learn the EVE Stack\n", "post.txt", "--name", "1 January post", "--use-by", "2027-01-01", "--from", "EVE", "--tags", "eve, linkedin", "--description", "For tomorrow");
        Assert.Null(no);
        Assert.Equal(("text", "Learn the EVE Stack", "EVE", "1 January post", "For tomorrow", Jan1), (note!.Kind, Encoding.UTF8.GetString(note.Contents), note.From, note.Name, note.Description, note.UseBy));
        Assert.Equal(["eve", "linkedin"], note.Tags!);
    }
    [Fact] public void Nothing_to_send() => Assert.Equal("There's nothing to keep.", Send(" \n", "post.txt").Refusal);
    [Fact] public void No_file_named() => Assert.StartsWith("Say what to send", Send("x").Refusal);
    [Fact] public void An_option_it_doesnt_know() => Assert.Equal("I don't know --nmae.", Send("x", "post.txt", "--nmae", "A").Refusal);
    [Fact] public void An_option_without_its_value() => Assert.Equal("--name needs something after it.", Send("x", "post.txt", "--name").Refusal);
    [Fact] public void A_date_it_cant_read() => Assert.StartsWith("I can't read that date", Send("x", "post.txt", "--use-by", "soon").Refusal);
    [Fact] public void Something_that_is_neither_text_nor_a_picture() => Assert.Equal("That's neither text nor a picture.", CopyBara.Send.Read(["send", "a.bin"], _ => [0xff, 0xfe, 0x00, 0x81], Today).Refusal);

    [Fact] public void A_sent_note_lands_on_the_pile() =>
        Assert.Equal(new Decision(new SentNoteKept(N1, "text", "EVE", Jan1, T)), Pile.Decide([], new KeepSentNote(N1, "text", "EVE", Jan1), T));
    [Fact] public void The_same_text_sent_twice_is_kept_once() =>
        Assert.Equal(new Decision(null, "That one is already on the pile."), Pile.Decide([new SentNoteKept(N1, "text", "EVE", null, T)], new KeepSentNote(N2, "text", "EVE", SameAs: N1), T));
    [Fact] public void A_note_taken_in_before_a_power_cut_isnt_taken_in_again_even_when_thrown_away() =>
        Assert.Equal(new Decision(null, "That one is already on the pile."), Pile.Decide([new SentNoteKept(N1, "text", "EVE", null, T), new ThrownAway(N1, T)], new KeepSentNote(N1, "text", "EVE"), T));
    [Fact] public void The_card_says_who_sent_it() =>
        Assert.Equal(new Row(N1, "text", T, null, Jan1, "EVE"), Pile.Project([new SentNoteKept(N1, "text", "EVE", Jan1, T)]).Single());
    [Fact] public void A_note_that_arrives_doesnt_take_away_your_undo() =>
        Assert.Equal(N1, Pile.LastThrown([new Kept(N1, "text", T), new ThrownAway(N1, T), new SentNoteKept(N2, "text", "EVE", null, T)]));

    [Fact]
    public void It_waits_in_the_inbox_and_leaves_nothing_behind()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var storage = new Storage(dir);
            storage.Send(N1, new("text", [1, 2], "EVE", "A name", null, ["eve"], Jan1));
            var (id, note) = new Storage(dir).Sent().Single();
            Assert.Equal((N1, "EVE", "A name", Jan1), (id, note.From, note.Name, note.UseBy)); Assert.Equal([1, 2], note.Contents);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(storage.Inbox));
            File.WriteAllText(Path.Combine(storage.Inbox, N2.ToString("N") + ".json"), "{ half a no"); // never written by send, so left alone
            Assert.Single(storage.Sent());
            storage.Taken(N1);
            Assert.Empty(storage.Sent()); Assert.Single(Directory.GetFiles(storage.Inbox));
        }
        finally { Directory.Delete(dir, true); }
    }
}
