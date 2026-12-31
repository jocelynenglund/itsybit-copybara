using CopyBara;
using Xunit;

/// <summary>The scenarios of "CopyBara · more on each note" in Event Book.</summary>
public class NoteTests
{
    static readonly DateTimeOffset T = new(2027, 1, 2, 20, 0, 0, TimeSpan.Zero);
    static readonly Guid N1 = Guid.NewGuid(), P1 = Guid.NewGuid();
    static readonly DateOnly Jan5 = new(2027, 1, 5);
    static Kept Note => new(N1, Pile.Text, T);
    static Kept Picture => new(P1, Pile.Picture, T);

    static void Then(Event[] given, object when, Event then) => Assert.Equal(new Decision(then), Pile.Decide(given, when, T));
    static void ThenNo(Event[] given, object when, string why) => Assert.Equal(new Decision(null, why), Pile.Decide(given, when, T));

    [Fact] public void A_note_gets_a_description() => Then([Note], new Describe(N1), new Described(N1, T));
    [Fact] public void A_thrown_away_note_cant_be_described() => ThenNo([Note, new ThrownAway(N1, T)], new Describe(N1), "That one is gone.");
    [Fact] public void A_note_gets_its_tags() => Then([Note], new Tag(N1), new Tagged(N1, T));
    [Fact] public void A_thrown_away_note_cant_be_tagged() => ThenNo([Note, new ThrownAway(N1, T)], new Tag(N1), "That one is gone.");
    [Fact] public void A_note_gets_a_date_to_use_it_by() => Then([Note], new SetUseBy(N1, Jan5), new UseBySet(N1, Jan5, T));
    [Fact] public void The_date_is_taken_away_again() => Then([Note, new UseBySet(N1, Jan5, T)], new SetUseBy(N1, null), new UseBySet(N1, null, T));
    [Fact] public void A_thrown_away_note_cant_get_a_date() => ThenNo([Note, new ThrownAway(N1, T)], new SetUseBy(N1, Jan5), "That one is gone.");
    [Fact] public void The_location_of_a_picture_is_copied() => Then([Picture], new CopyLocation(P1), new LocationCopied(P1, T));
    [Fact] public void A_text_has_no_location_to_copy() => ThenNo([Note], new CopyLocation(N1), "Only pictures have a location.");
    [Fact] public void The_location_of_a_thrown_away_picture_cant_be_copied() => ThenNo([Picture, new ThrownAway(P1, T)], new CopyLocation(P1), "That one is gone.");

    [Fact] public void On_the_date_itself_it_can_still_be_used() => Assert.Equal((Jan5, false), Card(Jan5, new UseBySet(N1, Jan5, T)));
    [Fact] public void The_day_after_it_is_marked_as_passed_and_stays() => Assert.Equal((Jan5, true), Card(Jan5.AddDays(1), new UseBySet(N1, Jan5, T)));
    [Fact] public void A_note_from_before_has_no_date() => Assert.Equal((null, false), Card(Jan5));
    [Fact] public void No_date_after_it_was_taken_away() => Assert.Equal((null, false), Card(Jan5.AddDays(1), new UseBySet(N1, Jan5, T), new UseBySet(N1, null, T)));
    static (DateOnly?, bool) Card(DateOnly today, params Event[] more) { var row = Pile.Project([Note, .. more]).Single(); return (row.UseBy, row.Passed(today)); }

    [Fact] public void A_word_in_the_description_finds_the_note() => Assert.True(Pile.Finds("january", null, "https://learn.itsybit.se/eve201/", "Link for the January post", []));
    [Fact] public void A_tag_finds_the_note() => Assert.True(Pile.Finds("linkedin", null, "Happy new year!", null, ["eve", "linkedin"]));
    [Fact] public void A_tag_can_be_searched_with_its_hash() => Assert.True(Pile.Finds("#eve", null, "x", null, ["eve"]));
    [Fact] public void A_word_that_is_nowhere_finds_nothing() => Assert.False(Pile.Finds("linkedin", "List", "Milk, bread", "For Saturday", ["home"]));
    [Fact] public void Tags_as_you_write_them() => Assert.Equal(["eve", "new year", "linkedin"], Pile.Tags(" #eve, new year,, #linkedin #EVE "));

    [Theory]
    [InlineData("2027-01-05", "2027-01-05")]
    [InlineData("5 Jan", "2028-01-05")] // that day has been this year, so the next one
    [InlineData("6 jan", "2027-01-06")]
    [InlineData("5 January 2029", "2029-01-05")]
    [InlineData("soon", null)]
    [InlineData("2027-02-30", null)]
    public void Dates_as_you_write_them(string written, string? date) => Assert.Equal(date is null ? null : DateOnly.Parse(date), Pile.Date(written, new(2027, 1, 6)));

    [Fact]
    public void A_pictures_location_is_its_file_also_for_one_kept_before()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var (storage, old) = (new Storage(dir), Guid.NewGuid());
            string File(Guid id, string ending = "") => Path.Combine(dir, "things", id.ToString("N") + ending);
            storage.Put(P1, Pile.Picture, [1, 2]);
            storage.Put(N1, Pile.Text, [3]);
            System.IO.File.WriteAllBytes(File(old), [4, 5]); // as 0.1.0 kept it
            storage.GivePicturesTheirEnding([P1, old]);
            Assert.Equal(File(P1, ".png"), storage.LocationOf(P1));
            Assert.Equal(File(old, ".png"), storage.LocationOf(old));
            Assert.Equal([4, 5], storage.Get(old)!);
            Assert.Equal(File(N1), storage.LocationOf(N1));
            storage.SetDescription(P1, "Secret"); storage.SetTags(P1, ["a", "b"]); Assert.Equal(["a", "b"], storage.TagsOf(P1));
            storage.Sweep([N1]); // thrown away: every file of it goes
            Assert.Equal([File(N1)], Directory.GetFiles(Path.Combine(dir, "things")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Events_written_by_the_first_version_still_load()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var storage = new Storage(dir);
            File.WriteAllText(Path.Combine(dir, "events.jsonl"), $"Kept {{\"Kind\":\"text\",\"Id\":\"{N1}\",\"At\":\"2027-01-02T20:00:00+00:00\"}}\n");
            storage.Append(new UseBySet(N1, Jan5, T));
            Assert.Equal([Note, new UseBySet(N1, Jan5, T)], storage.Load());
        }
        finally { Directory.Delete(dir, true); }
    }
}
