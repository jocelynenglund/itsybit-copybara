using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using CopyBara;
using Xunit;

[Collection("Screen")] // one at a time: they share the app
public class WidgetTests
{
    class Clock : TimeProvider
    {
        public DateTimeOffset At = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => At;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
    public class TestApp : App
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>One for all tests: the drawings are shared, and they belong to the thread that made them.</summary>
    public static readonly HeadlessUnitTestSession Screen = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    [Fact]
    public async Task A_pile_you_can_paste_from_later()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var session = Screen;
        try
        {
            await session.Dispatch(async () =>
            {
                var clock = new Clock();
                Widget Open() { var o = new Widget(new Storage(dir), clock); o.Show(); return o; }
                var w = Open();
                var things = () => Directory.GetFiles(Path.Combine(dir, "things")).Length;
                void Shot(string name) { if (Environment.GetEnvironmentVariable("SHOTS") is { } to) { Directory.CreateDirectory(to); w.CaptureRenderedFrame()!.Save(Path.Combine(to, name + ".png"), new PngBitmapEncoderOptions()); } }
                async Task Paste(string text) { await w.Clipboard!.SetTextAsync(text); w.Focus(); w.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control); await Task.Delay(20); clock.At = clock.At.AddMinutes(1); }
                async Task Until(Func<bool> done) { for (var i = 0; i < 200 && !done(); i++) await Task.Delay(10); Assert.True(done()); }
                int Bottom() => w.Position.Y + (int)w.Height;
                // resting: only the outline, in the corner; pointed at: as high as the pile
                await Until(() => w.Resting); var (corner, right) = (Bottom(), w.Position.X + (int)w.Width); Assert.Equal((Capybara.W, Math.Ceiling(Capybara.H)), (w.Width, w.Height)); Shot("rest-empty");
                w.MouseMove(new Point(80, 60)); await Until(() => w.Risen); Assert.Equal((corner, right), (Bottom(), w.Position.X + (int)w.Width)); Shot("empty"); var none = w.High;
                await w.KeepClipboard(); Assert.StartsWith("Nothing to keep", w.Says);

                const string post = "Since we've started doing HTTP codes: 201 Created.\n\nIn EVE 201 you create your own app. You plan it on a board, and the folders, the tests and a simple screen are generated from the plan. That works because every slice has the same shape.\n";
                await Paste(post); Assert.Equal("On the pile.", w.Says);
                await Paste(post); Assert.Equal("That one is already on the pile.", w.Says); Assert.Single(w.Showing);
                await Paste("https://learn.itsybit.se/eve201/");
                await Until(() => w.Risen); Assert.True(w.High > none, "higher with more on it"); var two = w.High;
                var (link, saved) = (w.Showing.First().Id, w.Showing.Last().Id);
                w.NameThing(saved, "EVE 201 post");

                // copying gives back exactly what was kept
                await w.Clipboard!.SetTextAsync("something else"); await w.CopyThing(saved);
                Assert.Equal(post, await w.Clipboard!.TryGetTextAsync()); Assert.StartsWith("Copied.", w.Says);

                // clicking a card draws it anew: that isn't leaving, so it stays up and you can read what it says
                var card = w.GetVisualDescendants().OfType<Button>().Last(b => b.Classes.Contains("copy")); var at = card.TranslatePoint(new Point(40, 20), w)!.Value;
                w.MouseMove(at); w.MouseDown(at, MouseButton.Left); w.MouseUp(at, MouseButton.Left); await Task.Delay(700); Assert.StartsWith("Copied.", w.Says); Assert.True(w.Risen);
                w.MouseMove(new Point(-20, -20)); await Until(() => w.Resting); w.MouseMove(new Point(80, 60)); await Until(() => w.Risen);

                // the eye: all of a long text, and back; a short one has none
                Button? Eye(string says) => w.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == says);
                void Click(Button b) { b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); w.UpdateLayout(); }
                var high = w.High; Click(Eye("Read all of it")!); Assert.EndsWith("every slice has the same shape.", w.Reading); await Until(() => w.Risen); Assert.Equal(high, w.High); // the pile stays as it is
                var bubble = w.OwnedWindows.OfType<Bubble>().Single(); bubble.UpdateLayout(); Assert.True(bubble.Position.Y + bubble.Height <= Bottom() - w.High + 1, "above the capybara");
                if (Environment.GetEnvironmentVariable("SHOTS") is { } shots) bubble.CaptureRenderedFrame()!.Save(Path.Combine(shots, "bubble.png"), new PngBitmapEncoderOptions());
                Click(Eye("Close the bubble")!); Assert.Null(w.Reading); Assert.Empty(w.OwnedWindows);
                Click(Eye("Read all of it")!); w.Lower(); Assert.Null(w.Reading); w.Raise(); await Until(() => w.Risen);
                await Until(() => w.Risen);

                // a picture
                using (var pic = new RenderTargetBitmap(new PixelSize(300, 120))) { using (var g = pic.CreateDrawingContext()) g.FillRectangle(Avalonia.Media.Brushes.Orange, new Rect(20, 20, 200, 60)); await w.Clipboard!.SetBitmapAsync(pic); await w.KeepClipboard(); }
                Assert.Equal(Pile.Picture, w.Showing.First().Kind); var picture = w.Showing.First().Id;
                await w.Clipboard!.SetTextAsync("x"); await w.CopyThing(picture); Assert.Equal(300, (await w.Clipboard!.TryGetBitmapAsync())!.PixelSize.Width);
                await Until(() => w.Risen); Shot("pile"); Assert.True(w.High > two, $"{w.High} should be more than {two}, empty {none}, screen {w.Screens.Primary!.WorkingArea}"); Assert.Equal(corner, Bottom()); Shot("pile");

                // thrown away can come back, and then it's really gone
                var three = w.High; w.ThrowAwayThing(link); await Until(() => w.Risen); Assert.True(w.High < three + 44); Shot("thrown"); Assert.Equal(2, w.Showing.Count()); w.Undo(); Assert.Equal(3, w.Showing.Count());
                w.ThrowAwayThing(link); var before = things(); await Paste("Something new"); Assert.Equal(before, things()); // one in, one out
                Assert.DoesNotContain("learn.itsybit.se", string.Concat(Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(File.ReadAllText)));

                // writing on a note with the keyboard, and Ctrl+V in the name box is for the name
                var rename = w.GetVisualDescendants().OfType<Button>().Last(b => b.Content as string == "Edit"); rename.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); w.UpdateLayout();
                await w.Clipboard!.SetTextAsync("New name"); w.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control); await Until(() => w.Risen); Shot("naming"); w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); w.UpdateLayout();
                Assert.Equal(3, w.Showing.Count()); Assert.Equal("New name", new Storage(dir).NameOf(w.Showing.First().Id));

                // more on the picture: a wrong date is said and nothing is lost, and it all shows on the card
                TextBox Field(string label) => w.GetVisualDescendants().OfType<TextBox>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == label);
                void Edit(Guid id) { var i = w.Showing.Reverse().ToList().FindIndex(r => r.Id == id); w.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string == "Edit").ElementAt(i).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); w.UpdateLayout(); }
                var store = new Storage(dir);
                Edit(picture); Field("Description").Text = "Cover for the January post"; Field("Tags").Text = "#eve, linkedin"; Field("Use by").Text = "soonish"; Field("Use by").Focus();
                w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); w.UpdateLayout(); Assert.StartsWith("I can't read that date", w.Says); Assert.Null(store.DescriptionOf(picture));
                Field("Use by").Text = "5 Jan"; await Until(() => w.Risen); Shot("editing"); w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); w.UpdateLayout();
                Assert.Equal(("Cover for the January post", new DateOnly(2027, 1, 5)), (store.DescriptionOf(picture), w.Showing.First(r => r.Id == picture).UseBy)); Assert.Equal(["eve", "linkedin"], store.TagsOf(picture));
                await Until(() => w.Risen); Shot("more"); string[] Texts() => [.. w.GetVisualDescendants().OfType<TextBlock>().Select(b => b.Text ?? "")];
                Assert.Contains("Cover for the January post", Texts()); Assert.Contains("#eve  #linkedin", Texts()); Assert.Contains(Texts(), t => t.StartsWith("Use by 5"));
                var day = clock.At; clock.At = new(2027, 1, 6, 9, 0, 0, TimeSpan.Zero); w.Lower(); w.Raise(); w.UpdateLayout(); Assert.Contains(Texts(), t => t.StartsWith("Past its date: 5")); await Until(() => w.Risen); Shot("passed"); clock.At = day;
                // Escape throws away what you wrote; going somewhere else keeps it
                Edit(picture); Field("Description").Text = "No"; Field("Description").Focus(); w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Assert.Equal("Cover for the January post", store.DescriptionOf(picture));
                Edit(saved); Field("Tags").Text = "eve"; w.Lower(); Assert.Equal(["eve"], store.TagsOf(saved));
                Edit(saved); Field("Description").Text = "The long one"; await w.CopyThing(picture); Assert.Equal("The long one", store.DescriptionOf(saved)); w.Raise();
                // where the picture is: a file other programs can open
                await w.CopyLocationOf(picture); var place = await w.Clipboard!.TryGetTextAsync(); Assert.EndsWith(".png", place); using (var there = new Bitmap(place!)) Assert.Equal(300, there.PixelSize.Width); Assert.StartsWith("Location copied.", w.Says);
                await w.CopyLocationOf(saved); Assert.Equal("Only pictures have a location.", w.Says);

                // another program sends a note: at once, but not into what you're writing, and Undo still works
                void Sent(string text) => new Storage(dir).Send(Guid.NewGuid(), new(Pile.Text, Encoding.UTF8.GetBytes(text), "EVE", "1 January post", "For tomorrow", ["eve"], new DateOnly(2027, 1, 1)));
                var had = w.Showing.Count(); Edit(saved); Field("Description").Text = "Half a sen"; Sent("Learn the EVE Stack"); await Task.Delay(150); Assert.Equal(had, w.Showing.Count()); Assert.Equal("Half a sen", Field("Description").Text);
                Field("Description").Focus(); w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); await Until(() => w.Showing.Count() == had + 1); w.UpdateLayout(); await Until(() => w.Risen); Shot("sent");
                Assert.Contains("From EVE", Texts()); Assert.Equal(("EVE", new DateOnly(2027, 1, 1)), (w.Showing.First().From, w.Showing.First().UseBy)); Assert.Equal("1 January post", store.NameOf(w.Showing.First().Id)); Assert.Empty(store.Sent());
                Sent("Learn the EVE Stack"); await Until(() => store.Sent().Count == 0); await Task.Delay(50); Assert.Equal(had + 1, w.Showing.Count());
                w.ThrowAwayThing(w.Showing.First().Id); Sent("Another"); await Until(() => w.Showing.Count() == had + 1); w.Undo(); Assert.Equal(had + 2, w.Showing.Count());
                foreach (var gone in w.Showing.Take(2).ToList()) w.ThrowAwayThing(gone.Id);

                foreach (var s in new[] { "ada@example.com", "Buy milk", "Kind regards,\nAda" }) await Paste(s);
                var search = w.GetVisualDescendants().OfType<TextBox>().First(b => b.PlaceholderText == "Search, #tag"); Assert.True(search.IsVisible); search.Text = "201"; w.UpdateLayout(); Assert.Equal([saved], w.Showing.Select(r => r.Id)); await Until(() => w.Risen); Shot("search"); search.Text = "january"; Assert.Equal([picture], w.Showing.Select(r => r.Id)); search.Text = "#eve"; Assert.Equal(new[] { picture, saved }.ToHashSet(), w.Showing.Select(r => r.Id).ToHashSet()); search.Text = "";
                // a pile higher than the screen stops at its top, and the rest scrolls
                for (var i = 0; i < 14; i++) await Paste($"Note number {i}\nwith two lines"); await Until(() => w.Risen); var tall = w.Screens.Primary!.WorkingArea.Height; Assert.InRange(w.High, tall - 80, tall); var sv = w.GetVisualDescendants().OfType<ScrollViewer>().First(x => x.Content is StackPanel); Assert.True(sv.Offset.Y > 0 && Math.Abs(sv.Offset.Y + sv.Viewport.Height - sv.Extent.Height) < 2, "the newest shows"); Assert.Equal(corner, Bottom()); Shot("tall");
                // dropped somewhere else: it goes back down to the edge, and stays there
                w.MovedTo(new PixelPoint(500, 40)); Assert.Equal((800, corner), (w.Position.X + (int)w.Width, Bottom()));
                w.Lower(); await Until(() => w.Resting); Assert.Equal((800, corner), (w.Position.X + (int)w.Width, Bottom())); Assert.Equal(Capybara.W, w.Width); Shot("rest");

                // everything is there next time; the last thing thrown away isn't
                w.ThrowAwayThing(w.Showing.First().Id); var left = w.Showing.Select(r => r.Id).ToList(); w.Close(); new Storage(dir).Send(Guid.NewGuid(), new(Pile.Text, [65], "EVE")); Assert.Equal(800, new Storage(dir).LoadSettings().Right);
                clock.At = clock.At.AddDays(1); w = Open(); await Until(() => w.Showing.Count() == left.Count + 1); Assert.Equal(left, w.Showing.Skip(1).Select(r => r.Id)); // and what was sent while it was closed w.Undo(); Assert.Equal("That one is gone.", w.Says); w.Close();
                return true;
            }, CancellationToken.None);
        }
        finally { Directory.Delete(dir, true); }
    }
}
