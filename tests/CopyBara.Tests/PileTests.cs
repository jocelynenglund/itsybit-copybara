using CopyBara;
using Xunit;

public class PileTests
{
    static readonly DateTimeOffset T = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
    static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    static Kept KeptA => new(A, Pile.Text, T);
    static Kept KeptB => new(B, Pile.Picture, T.AddMinutes(1));

    static void Then(Event[] given, object when, Event then) => Assert.Equal(new Decision(then), Pile.Decide(given, when, T));
    static void ThenNo(Event[] given, object when, string why) => Assert.Equal(new Decision(null, why), Pile.Decide(given, when, T));
    static Guid[] Shows(params Event[] given) => [.. Pile.Project(given).Select(r => r.Id)];

    [Fact] public void Keeps_something() => Then([], new Keep(A, Pile.Text), KeptA);
    [Fact] public void The_same_thing_twice_is_refused() => ThenNo([KeptA], new Keep(B, Pile.Text, SameAs: A), "That one is already on the pile.");
    [Fact] public void The_same_thing_is_welcome_again_after_it_was_thrown_away() => Then([KeptA, new ThrownAway(A, T)], new Keep(B, Pile.Text, SameAs: A), new Kept(B, Pile.Text, T));
    [Fact] public void Copies() => Then([KeptA], new Copy(A), new Copied(A, T));
    [Fact] public void Names() => Then([KeptA], new Name(A), new Named(A, T));
    [Fact] public void Throws_away() => Then([KeptA], new ThrowAway(A), new ThrownAway(A, T));
    [Fact] public void What_is_gone_cant_be_copied() => ThenNo([KeptA, new ThrownAway(A, T)], new Copy(A), "That one is gone.");
    [Fact] public void Takes_back_the_last_one() => Then([KeptA, new ThrownAway(A, T)], new TakeBack(A), new TakenBack(A, T));
    [Fact] public void Too_late_to_take_back() => ThenNo([KeptA, new ThrownAway(A, T), KeptB], new TakeBack(A), "That one is gone.");

    [Fact] public void Newest_on_top() => Assert.Equal([B, A], Shows(KeptA, KeptB));
    [Fact] public void Thrown_away_is_off_the_pile() => Assert.Equal([B], Shows(KeptA, KeptB, new ThrownAway(A, T)));
    [Fact] public void Taken_back_goes_where_it_was() => Assert.Equal([B, A], Shows(KeptA, KeptB, new ThrownAway(A, T), new TakenBack(A, T)));
    [Fact] public void Says_when_it_was_copied() => Assert.Equal(T.AddHours(1), Pile.Project([KeptA, new Copied(A, T.AddHours(1))]).Single().CopiedAt);
}
