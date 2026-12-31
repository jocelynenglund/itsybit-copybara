using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Platform;
using Avalonia.Threading;

namespace CopyBara;

/// <summary>Rests in the corner as an outline. Point at it and it rises, as high as its pile is.</summary>
public class Widget : Window
{
    const double Wide = 300;
    static readonly IBrush Ink = Brush.Parse("#17302F"), Muted = Brush.Parse("#51696A"), Late = Brush.Parse("#A3341F"), Paper = Brush.Parse("#FFFDF6"), Lit = Brush.Parse("#FFF0B8"), Yuzu = Brush.Parse("#F6C62F"), YuzuLit = Brush.Parse("#FFD95C"), Pool = Brush.Parse("#17616B"), Edge = Brush.Parse("#5517302F"), Clear = Brushes.Transparent;

    readonly Storage storage;
    readonly TimeProvider clock;
    readonly List<Event> events;
    readonly Capybara capybara = new() { HorizontalAlignment = HorizontalAlignment.Right };
    readonly StackPanel list = new() { Spacing = 4 };
    readonly ScrollViewer scroll;
    readonly TextBox search = new() { PlaceholderText = "Search, #tag", PlaceholderForeground = Muted, CornerRadius = new(8), Background = Paper, Foreground = Ink, Width = 116, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 6), IsVisible = false };
    readonly TextBlock says = new() { Foreground = Paper, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    readonly Border foot;
    readonly Button undo;
    readonly StackPanel stack;
    readonly Canvas ground = new() { Background = Brushes.Transparent, ClipToBounds = true };
    readonly DispatcherTimer moving, waiting, dropped;
    readonly FileSystemWatcher inbox;
    Settings settings;
    Guid? editing, reading;      // reading: the note the capybara reads out in its bubble
    Bubble? bubble;
    bool inBubble;
    Action? finish;              // saves what is being written, once
    double shown = Capybara.H;   // how much of the stack is above the edge of the screen
    int justDrawn;
    bool up, inside, dragging, menuOpen;
    PointerPressedEventArgs? press;
    Point pressedAt;

    public Widget(Storage storage, TimeProvider clock)
    {
        (this.storage, this.clock) = (storage, clock);
        settings = storage.LoadSettings();
        events = storage.Load();
        Sweep(evenTheLast: true);
        try { storage.GivePicturesTheirEnding(Pile.Project(events).Where(r => r.Kind == Pile.Picture).Select(r => r.Id)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* it can still be shown and copied as it is */ }

        Title = "CopyBara";
        (Width, Height) = (Capybara.W, Capybara.H);
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        (Topmost, ShowInTaskbar, ShowActivated, CanResize) = (true, false, false, false);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        Icon = new WindowIcon(typeof(Widget).Assembly.GetManifestResourceStream("icon.png")!);
        Look();

        var keep = new Button { Content = "Keep what I copied", Classes = { "keep" }, HorizontalAlignment = HorizontalAlignment.Stretch };
        keep.Click += async (_, _) => await KeepClipboard();
        undo = new Button { Content = "Undo", Classes = { "plain", "light" }, IsVisible = false };
        undo.Click += (_, _) => Undo();
        AutomationProperties.SetLiveSetting(says, AutomationLiveSetting.Polite);
        var line = new Grid { ColumnDefinitions = new("*,Auto"), Children = { says, undo } };
        Grid.SetColumn(undo, 1);
        foot = new Border { Background = Pool, CornerRadius = new(8), Padding = new(12, 5, 6, 5), MinHeight = 34, IsVisible = false, Child = line };
        scroll = new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // The newest and the button are at the bottom, where the pointer already is.
        stack = new StackPanel { Width = Wide, Children = { new Panel { Children = { search, capybara } }, new StackPanel { Spacing = 6, Margin = new(0, 0, 0, 6), Children = { scroll, foot, keep } } } };
        Canvas.SetRight(stack, 0);
        ground.Children.Add(stack);
        Content = ground;

        ContextMenu = new ContextMenu();
        ContextMenu.Opening += (_, _) => { menuOpen = true; FillMenu(); };
        ContextMenu.Closed += (_, _) => { menuOpen = inside = false; Leave(); };
        FillMenu();

        moving = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => Step());
        waiting = new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Normal, (_, _) => { waiting!.Stop(); if (!Busy) Lower(); });
        dropped = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => Dropped());
        moving.Stop(); waiting.Stop(); dropped.Stop();

        search.TextChanged += (_, _) => { Draw(); };
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        PointerEntered += (_, _) => { inside = true; Raise(); };
        // Drawing the cards anew takes away the one under the pointer, and that looks like leaving too.
        PointerExited += (_, _) => { if (justDrawn > 0) return; inside = false; Leave(); };
        Deactivated += (_, _) => Leave();
        PositionChanged += (_, _) => { if (dragging) { dropped.Stop(); dropped.Start(); } };
        inbox = new FileSystemWatcher(storage.Inbox, "*.json");
        inbox.Renamed += (_, _) => Dispatcher.UIThread.Post(TakeIn);
        inbox.Created += (_, _) => Dispatcher.UIThread.Post(TakeIn);
        Opened += (_, _) => { Place(); inbox.EnableRaisingEvents = true; TakeIn(); };
        Closing += (_, _) => { finish?.Invoke(); Sweep(evenTheLast: true); };
        Closed += (_, _) => { moving.Stop(); waiting.Stop(); dropped.Stop(); inbox.Dispose(); };
        Draw();
    }

    // ---- Rising and resting. At rest the window is only as big as the capybara, so it's not in the way of what's behind it.
    bool Busy => inside || inBubble || dragging || menuOpen || IsActive && (editing is not null || search.IsFocused);
    // It has two sizes: tall as the screen while it's up or on its way, small at rest. Changing size shows as a flicker,
    // so it only happens while there's nothing to see: the capybara dives under the edge and comes back.
    bool tall, turning;
    double Goal => !tall ? Capybara.H : up ? Math.Max(Capybara.H, stack.DesiredSize.Height) : 0;
    public double High => shown;
    public bool Risen => up && tall && !turning && shown == Goal;
    public bool Resting => !up && !tall && !turning && shown == Goal;

    public void Raise()
    {
        waiting.Stop();
        if (up) return;
        TakeIn(); // in case the computer didn't say that something arrived
        up = true;
        search.IsVisible = Pile.Project(events).Count > 0;
        Fit();
        ToNewest();
    }
    void ToNewest() => Dispatcher.UIThread.Post(scroll.ScrollToEnd, DispatcherPriority.Loaded);
    void Leave() { if (up) { waiting.Stop(); waiting.Start(); } }
    public void Lower() { finish?.Invoke(); up = false; editing = null; Read(null); search.Text = ""; Say(""); Draw(); }

    /// <summary>As high as the pile is, and no higher than the screen.</summary>
    void Fit()
    {
        var most = Area is { } a ? a.Area.Height / a.Scaling - 8 : 800;
        scroll.MaxHeight = double.PositiveInfinity;
        Measured();
        if (stack.DesiredSize.Height > most) { scroll.MaxHeight = Math.Max(80, scroll.DesiredSize.Height - (stack.DesiredSize.Height - most)); Measured(); }
        Go();
    }

    void Go()
    {
        if (turning) return;
        if (up && !tall || !up && tall && shown == 0) { Turn(); return; }
        Reshape();
        if (shown != Goal) moving.Start();
    }

    /// <summary>Out of sight, change size, and back once the screen has caught up.</summary>
    async void Turn()
    {
        turning = true;
        moving.Stop();
        stack.Opacity = 0;
        await Task.Delay(40);
        (tall, shown) = (!tall, 0);
        Reshape();
        await Task.Delay(100);
        (turning, stack.Opacity) = (false, 1);
        Go();
    }

    /// <summary>A new card only counts in the height once the list has been laid out again.</summary>
    void Measured() { if (IsVisible) UpdateLayout(); else stack.Measure(Size.Infinity); }

    void Step()
    {
        var left = Goal - shown;
        shown = Math.Abs(left) < 1.5 ? Goal : shown + left * .24;
        Reshape();
        if (shown == Goal) { moving.Stop(); Go(); }
    }

    void Reshape()
    {
        var (w, h) = !tall ? (Capybara.W, Math.Ceiling(Capybara.H)) : (Wide, Area is { } a ? Math.Floor(a.Area.Height / a.Scaling) : 800);
        capybara.Colour = Math.Clamp((shown - Capybara.H) / 60, 0, 1);
        if (w != Width || h != Height)
        {
            (Width, Height) = (w, h);
            Place();
        }
        Canvas.SetTop(stack, h - shown);
        PlaceBubble();
    }

    public string? Reading => bubble?.Text;

    /// <summary>Opens the bubble with all of a note, or closes it.</summary>
    void Read(Guid? id)
    {
        bubble?.Close();
        (bubble, reading, inBubble) = (null, null, false);
        if (id is not { } note || storage.Get(note) is not { } contents) return;
        reading = note;
        bubble = new Bubble(Encoding.UTF8.GetString(contents).Trim());
        // Going from the pile into the bubble isn't leaving.
        bubble.PointerEntered += (_, _) => { inBubble = true; waiting.Stop(); };
        bubble.PointerExited += (_, _) => { inBubble = false; Leave(); };
        bubble.PointerPressed += (_, _) => { Read(null); Draw(); Leave(); };
        PlaceBubble();
        bubble.Show(this);
    }

    void PlaceBubble()
    {
        if (bubble is null || Area is not { } a) return;
        int Px(double size) => (int)Math.Round(size * a.Scaling);
        // Where the window ends up, not where it is: it may still be rising.
        var (w, h) = (Px(Wide), Px(Goal));
        var at = new PixelRect(Position.X + Px(Width) - w, a.Area.Bottom - h, w, h);
        bubble.PlaceBy(at, new(at.Right - Px(140), at.Y + Px(40)), a.Area, a.Scaling);
    }

    Screen? Main => Screens.Primary ?? Screens.All.FirstOrDefault(); // not every computer says which one is the main one
    (PixelRect Area, double Scaling)? Area
    {
        get
        {
            var s = settings.Right is { } r && settings.Bottom is { } b ? Screens.ScreenFromPoint(new PixelPoint(r - 20, b - 20)) ?? Main : Main;
            return s is null ? null : (s.WorkingArea, s.Scaling);
        }
    }

    /// <summary>Always on the bottom edge, so it can rise. You choose where along it.</summary>
    void Place()
    {
        if (Area is not { } a) return;
        var (w, h) = (Width, Height);
        var right = Math.Clamp(settings.Right ?? a.Area.Right - (int)(16 * a.Scaling), a.Area.X + (int)(Wide * a.Scaling), a.Area.Right);
        var to = new PixelPoint(right - (int)Math.Round(w * a.Scaling), a.Area.Bottom - (int)Math.Round(h * a.Scaling));
        Position = to;
        // Some window managers drop a move that arrives together with a resize, so ask again.
        foreach (var ms in new[] { 30, 150 })
            DispatcherTimer.RunOnce(() => { if (Width == w && Height == h && Position != to && !dragging) Position = to; }, TimeSpan.FromMilliseconds(ms));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && !e.Handled) (press, pressedAt) = (e, e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        // Above the pile the window is empty: being there is the same as having left.
        var over = new Rect(Bounds.Size).Contains(e.GetPosition(this)) && (!Risen || e.GetPosition(this).Y >= Height - shown);
        if (!inside && over) { inside = true; Raise(); }
        else if (inside && !over && press is null && !dragging) { inside = false; Leave(); }
        if (press is null || Point.Distance(pressedAt, e.GetPosition(this)) < 4) return;
        var start = press;
        (press, dragging) = (null, true);
        dropped.Start();
        BeginMoveDrag(start);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); press = null; }

    void Dropped()
    {
        dropped.Stop();
        if (!dragging) return;
        dragging = inside = false; // the next move says if it's still there
        MovedTo(Position);
        Leave();
    }

    /// <summary>It stays where along the edge you dropped it, on the screen you dropped it on.</summary>
    public void MovedTo(PixelPoint p)
    {
        var scaling = DesktopScaling;
        var corner = p + new PixelPoint((int)(Width * scaling), (int)(Height * scaling));
        var middle = p + new PixelPoint((int)(Width * scaling / 2), (int)(Height * scaling / 2));
        if ((Screens.ScreenFromPoint(middle) ?? Main) is not { } s) return;
        settings = settings with { Right = corner.X, Bottom = s.WorkingArea.Bottom };
        try { storage.Save(settings); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Fit();
        Place();
    }

    void FillMenu()
    {
        var items = ContextMenu!.Items;
        items.Clear();
        items.Add(Item("Keep what I copied", () => _ = KeepClipboard()));
        items.Add(Item("Start when I log in", () => Autostart.Set(!Autostart.IsOn), Autostart.IsOn));
        items.Add(new Separator());
        items.Add(Item("Quit", Close));
    }

    static MenuItem Item(string header, Action act, bool ticked = false)
    {
        var item = new MenuItem { Header = header, Icon = ticked ? new TextBlock { Text = "✓" } : null };
        item.Click += (_, _) => act();
        return item;
    }

    // ---- The pile
    public string Says => says.Text ?? "";
    public IEnumerable<Row> Showing => Pile.Project(events).Where(Matches);
    static string Mod => OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";

    async void OnKey(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        if (e.Key == Key.Escape && bubble is not null) { e.Handled = true; Read(null); Draw(); return; }
        if (e.Source is TextBox) { if (e.Key == Key.Escape && search.IsFocused) { search.Text = ""; Focus(); e.Handled = true; } return; }
        if (ctrl && e.Key == Key.V) { e.Handled = true; await KeepClipboard(); }
        else if (ctrl && e.Key == Key.Z && undo.IsVisible) { e.Handled = true; Undo(); }
        else if (ctrl && e.Key == Key.F && search.IsVisible) { e.Handled = true; search.Focus(); }
    }

    public async Task KeepClipboard()
    {
        try
        {
            // Text first: a copied cell or web page often has a picture of itself along.
            if (await Clipboard!.TryGetTextAsync() is { } text && text.Trim() != "") { Keep(Pile.Text, Encoding.UTF8.GetBytes(text)); return; }
            if (await Clipboard!.TryGetBitmapAsync() is { } picture)
            {
                using var png = new MemoryStream();
                picture.Save(png, new PngBitmapEncoderOptions());
                Keep(Pile.Picture, png.ToArray());
                return;
            }
            Say("Nothing to keep yet. Copy some text or a picture first.");
        }
        catch (Exception e) { Say("Couldn't keep that: " + e.Message); }
    }

    void Keep(string kind, byte[] contents)
    {
        var id = Guid.NewGuid();
        // The contents first: if that fails, nothing has happened.
        if (Do(new Keep(id, kind, Same(kind, contents)), "On the pile.", () => storage.Put(id, kind, contents))) { capybara.Hop(); ToNewest(); }
    }

    /// <summary>Puts what other programs sent on the pile. Not while you're writing on a note: then it waits until you're done.</summary>
    void TakeIn()
    {
        if (editing is not null) return;
        List<(Guid, SentNote)> sent;
        try { sent = storage.Sent(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var (id, note) in sent)
        {
            var same = Same(note.Kind, note.Contents);
            var d = Pile.Decide(events, new KeepSentNote(id, note.Kind, note.From, note.UseBy, same), clock.GetUtcNow());
            try
            {
                if (d.Event is { } kept)
                {
                    storage.Put(id, note.Kind, note.Contents);
                    storage.SetName(id, note.Name ?? "");
                    storage.SetDescription(id, note.Description ?? "");
                    storage.SetTags(id, note.Tags ?? []);
                    storage.Append(kept);
                    events.Add(kept);
                    capybara.Hop();
                }
                storage.Taken(id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // it stays in the inbox for the next time
        }
        if (sent.Count == 0) return;
        Draw();
        if (up) ToNewest();
    }

    Guid? Same(string kind, byte[] contents)
    {
        var hash = SHA256.HashData(contents);
        return Pile.Project(events).Where(r => r.Kind == kind).FirstOrDefault(r => storage.Get(r.Id) is { } c && SHA256.HashData(c).SequenceEqual(hash))?.Id;
    }

    public async Task CopyThing(Guid id)
    {
        if (storage.Get(id) is not { } contents || Pile.Project(events).FirstOrDefault(r => r.Id == id) is not { } row) { Say("That one is gone."); return; }
        try
        {
            if (row.Kind == Pile.Picture) await Clipboard!.SetBitmapAsync(new Bitmap(new MemoryStream(contents)));
            else await Clipboard!.SetTextAsync(Encoding.UTF8.GetString(contents));
        }
        catch (Exception e) { Say("Couldn't copy that: " + e.Message); return; }
        if (Do(new Copy(id), $"Copied. Paste it with {Mod}V.")) capybara.Hop();
    }

    public async Task CopyLocationOf(Guid id)
    {
        if (Pile.Decide(events, new CopyLocation(id), clock.GetUtcNow()).Refusal is { } no) { Say(no); return; }
        if (storage.LocationOf(id) is not { } file) { Say("That one is gone."); return; }
        try { await Clipboard!.SetTextAsync(file); }
        catch (Exception e) { Say("Couldn't copy that: " + e.Message); return; }
        if (Do(new CopyLocation(id), $"Location copied. Paste it with {Mod}V.")) capybara.Hop();
    }

    public void ThrowAwayThing(Guid id) => Do(new ThrowAway(id), "Thrown away.");
    public void Undo() { if (Pile.LastThrown(events) is { } id && storage.Get(id) is not null) Do(new TakeBack(id), "It's back."); else Say("That one is gone."); }
    public void NameThing(Guid id, string name) { Do(new Name(id), name == "" ? "No name." : "Named.", () => storage.SetName(id, name)); }

    public void DescribeThing(Guid id, string description) => Do(new Describe(id), "Saved.", () => storage.SetDescription(id, description));
    public void TagThing(Guid id, string[] tags) => Do(new Tag(id), "Saved.", () => storage.SetTags(id, tags));
    public void UseThingBy(Guid id, DateOnly? date) => Do(new SetUseBy(id, date), "Saved.");
    DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().Date);

    bool Do(object command, string done, Action? before = null)
    {
        finish?.Invoke(); // what you were writing on another note isn't lost
        var d = Pile.Decide(events, command, clock.GetUtcNow());
        if (d.Event is null) { Draw(); Say(d.Refusal!); return false; }
        try { before?.Invoke(); storage.Append(d.Event); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Draw(); Say("Couldn't save that: " + e.Message); return false; }
        events.Add(d.Event);
        Sweep(evenTheLast: false);
        Draw();
        Say(done);
        return true;
    }

    void Sweep(bool evenTheLast)
    {
        var keep = Pile.Project(events).Select(r => r.Id);
        if (!evenTheLast && Pile.LastThrown(events) is { } last) keep = keep.Append(last);
        try { storage.Sweep(keep); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Couldn't delete what you threw away: " + e.Message); }
    }

    void Say(string text) { says.Text = text; foot.IsVisible = text != "" || undo.IsVisible; Fit(); }

    bool Matches(Row r)
    {
        if (!search.IsVisible || search.Text is not { Length: > 0 } q) return true;
        return Pile.Finds(q, storage.NameOf(r.Id), r.Kind == Pile.Text ? Encoding.UTF8.GetString(storage.Get(r.Id) ?? []) : null, storage.DescriptionOf(r.Id), storage.TagsOf(r.Id));
    }

    void Draw()
    {
        var all = Pile.Project(events);
        capybara.Count = all.Count;
        search.IsVisible = up && all.Count > 0; // beside the capybara, and only when it has risen: at rest the window is just the outline
        undo.IsVisible = Pile.LastThrown(events) is { } last && storage.Get(last) is not null;
        var rows = all.Where(Matches).ToList();
        if (reading is { } read && all.All(r => r.Id != read)) Read(null);
        justDrawn++;
        Dispatcher.UIThread.Post(() => DispatcherTimer.RunOnce(() => justDrawn--, TimeSpan.FromMilliseconds(100)), DispatcherPriority.Background);
        list.Children.Clear();
        foreach (var r in Enumerable.Reverse(rows)) list.Children.Add(Card(r)); // the newest nearest the pointer
        if (rows.Count == 0) list.Children.Add(new Border { Background = Paper, CornerRadius = new(8), Padding = new(12, 10), Child = new TextBlock
        {
            Text = all.Count > 0 ? "Nothing like that on the pile." : "Copy something you'll want to paste later, and press the yellow button. Click it when you need it.",
            Foreground = Ink, TextWrapping = TextWrapping.Wrap, LineHeight = 20,
        } });
        foot.IsVisible = Says != "" || undo.IsVisible;
        Fit();
    }

    Control Card(Row r)
    {
        var contents = storage.Get(r.Id) ?? [];
        var name = storage.NameOf(r.Id);
        var text = r.Kind == Pile.Text ? Encoding.UTF8.GetString(contents) : "";
        var body = new StackPanel { Spacing = 3 };
        if (name is not null && editing != r.Id) body.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.Bold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis });
        if (r.Kind == Pile.Picture)
        {
            try { body.Children.Add(new Image { Source = Bitmap.DecodeToHeight(new MemoryStream(contents), 180), MaxHeight = 90, HorizontalAlignment = HorizontalAlignment.Left }); }
            catch (Exception) { body.Children.Add(new TextBlock { Text = "A picture that can't be shown" }); }
        }
        else body.Children.Add(new TextBlock { Text = Preview(text), MaxLines = name is null ? 3 : 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 19 });
        if (editing != r.Id)
        {
            if (storage.DescriptionOf(r.Id) is { } description) body.Children.Add(new TextBlock { Text = description, FontStyle = FontStyle.Italic, MaxLines = 3, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis });
            if (storage.TagsOf(r.Id) is { Length: > 0 } tags) body.Children.Add(new TextBlock { Text = string.Join("  ", tags.Select(t => "#" + t)), Foreground = Pool, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            if (r.UseBy is { } by) body.Children.Add(new TextBlock { Text = (r.Passed(Today) ? "Past its date: " : "Use by ") + Day(by), Foreground = r.Passed(Today) ? Late : Ink, FontWeight = FontWeight.Bold, FontSize = 13 });
        }
        if (r.From is not null) body.Children.Add(new TextBlock { Text = "From " + r.From, Foreground = Muted, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
        body.Children.Add(new TextBlock { Text = r.CopiedAt is { } at ? "Copied " + When(at) : "Kept " + When(r.KeptAt), Foreground = Muted, FontSize = 12, Margin = new(0, 0, 0, r.Kind == Pile.Picture ? 24 : 0) }); // three buttons need a line of their own

        var copy = new Button { Content = body, Classes = { "copy" } };
        AutomationProperties.SetName(copy, "Copy " + (name ?? (r.Kind == Pile.Picture ? "picture" : Preview(text)[..Math.Min(60, Preview(text).Length)])));
        ToolTip.SetTip(copy, "Click to copy"); ToolTip.SetShowDelay(copy, 900);
        copy.Click += async (_, _) => await CopyThing(r.Id);

        var edit = new Button { Content = "Edit", Classes = { "plain" }, IsVisible = editing != r.Id };
        ToolTip.SetTip(edit, "Name, description, tags, date");
        edit.Click += (_, _) => { finish?.Invoke(); editing = r.Id; Draw(); };
        var away = new Button { Content = "Throw away", Classes = { "plain" } };
        away.Click += (_, _) => ThrowAwayThing(r.Id);
        var doing = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 6, 4), Children = { edit, away } };
        if (r.Kind == Pile.Text && editing != r.Id && IsCut(text, name is null ? 3 : 2))
        {
            var says = reading == r.Id ? "Close the bubble" : "Read all of it";
            var eye = new Button { Content = Eye(reading == r.Id), Classes = { "plain" }, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(eye, says);
            ToolTip.SetTip(eye, says);
            eye.Click += (_, _) => { finish?.Invoke(); Read(reading == r.Id ? null : r.Id); Draw(); };
            doing.Children.Insert(0, eye);
        }
        if (r.Kind == Pile.Picture)
        {
            var location = new Button { Content = "Copy location", Classes = { "plain" } };
            ToolTip.SetTip(location, "Where the picture's file is");
            location.Click += async (_, _) => await CopyLocationOf(r.Id);
            doing.Children.Insert(0, location);
        }

        var inside = new StackPanel { Children = { new Panel { Children = { copy, doing } } } };
        if (editing == r.Id) inside.Children.Insert(0, Form(r, name ?? ""));
        return new Border { Background = Paper, BorderBrush = Edge, BorderThickness = new(1), CornerRadius = new(8), ClipToBounds = true, Child = inside };
    }

    /// <summary>Everything you can say about a note. Enter or Save keeps it, and so does going somewhere else. Escape doesn't.</summary>
    Control Form(Row r, string name)
    {
        var (description, tags) = (storage.DescriptionOf(r.Id) ?? "", string.Join(", ", storage.TagsOf(r.Id)));
        var date = r.UseBy?.ToString("yyyy-MM-dd") ?? "";
        var form = new StackPanel { Spacing = 6, Margin = new(10, 10, 10, 0) };
        TextBox Box(string label, string text, string hint, int most)
        {
            var box = new TextBox { Text = text, PlaceholderText = hint, MaxLength = most };
            AutomationProperties.SetName(box, label);
            form.Children.Add(new StackPanel { Spacing = 2, Children = { new TextBlock { Text = label, Foreground = Muted, FontSize = 12 }, box } });
            return box;
        }
        var nameBox = Box("Name", name, "", 80);
        var descriptionBox = Box("Description", description, "", 300);
        var tagsBox = Box("Tags", tags, "eve, linkedin", 200);
        var dateBox = Box("Use by", date, "2027-01-05 or 5 Jan", 20);
        static string Said(TextBox box) => box.Text?.Trim() ?? "";
        DateOnly? Date() => Pile.Date(Said(dateBox), Today);
        bool DateIsWrong() => Said(dateBox) != "" && Date() is null;

        void Close() { finish = null; editing = null; Dispatcher.UIThread.Post(TakeIn); }
        void Keep()
        {
            Close();
            var wrong = DateIsWrong();
            if (Said(nameBox) != name) NameThing(r.Id, Said(nameBox));
            if (Said(descriptionBox) != description) DescribeThing(r.Id, Said(descriptionBox));
            if (Pile.Tags(Said(tagsBox)) is var now && !now.SequenceEqual(storage.TagsOf(r.Id))) TagThing(r.Id, now);
            if (!wrong && Date() is var by && by != r.UseBy) UseThingBy(r.Id, by);
            Draw();
            if (wrong) Say("Saved without the date: " + DateHelp);
        }
        void Save()
        {
            if (DateIsWrong()) { Say("I can't read that date: " + DateHelp); dateBox.Focus(); return; }
            Keep();
            Focus();
        }
        finish = Keep;

        var save = new Button { Content = "Save", Classes = { "keep" }, HorizontalAlignment = HorizontalAlignment.Stretch };
        save.Click += (_, _) => Save();
        form.Children.Add(save);
        form.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); Draw(); Focus(); }
            else if (e.Key == Key.Enter && e.Source is TextBox) { e.Handled = true; Save(); }
        };
        nameBox.AttachedToVisualTree += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
        return form;
    }
    const string DateHelp = "write the date like 2027-01-05 or 5 Jan.";

    /// <summary>An eye, crossed out when a click closes it again.</summary>
    static Control Eye(bool open) => new Avalonia.Controls.Shapes.Path
    {
        Data = Geometry.Parse("M1 7 C4 2 14 2 17 7 C14 12 4 12 1 7 Z M9 4.8 A2.2 2.2 0 1 1 8.99 4.8" + (open ? " M3 13 L15 1" : "")),
        Stroke = Muted, StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Width = 18, Height = 14,
    };

    /// <summary>Does the card leave some of this text out? Measured the way it's drawn.</summary>
    bool IsCut(string text, int lines)
    {
        if (text.Length > 2000) return true;
        var all = new TextBlock { Text = Preview(text), TextWrapping = TextWrapping.Wrap, LineHeight = 19, FontFamily = FontFamily, FontSize = FontSize };
        all.Measure(new Size(Wide - 2 - 24, double.PositiveInfinity));
        return all.DesiredSize.Height > lines * 19 + 1;
    }

    static string Preview(string text) => string.Join("\n", text.Length > 2000 ? text[..2000].Split('\n').Select(l => l.Trim()).Where(l => l != "") : text.Split('\n').Select(l => l.Trim()).Where(l => l != ""));

    string When(DateTimeOffset at)
    {
        var (there, now) = (TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone), clock.GetLocalNow());
        return (now.Date - there.Date).Days switch { 0 => $"today {there:HH:mm}", 1 => $"yesterday {there:HH:mm}", _ => there.ToString(there.Year == now.Year ? "d MMM" : "d MMM yyyy") };
    }

    string Day(DateOnly d) => d.ToString(d.Year == Today.Year ? "d MMM" : "d MMM yyyy");

    void Look()
    {
        void Button(string kind, IBrush back, IBrush over, IBrush ink, Thickness padding, Action<Style>? more = null)
        {
            var normal = new Style(x => x.OfType<Button>().Class(kind)) { Setters = { new Setter(BackgroundProperty, back), new Setter(ForegroundProperty, ink), new Setter(PaddingProperty, padding), new Setter(BorderThicknessProperty, new Thickness(0)), new Setter(CursorProperty, new Cursor(StandardCursorType.Hand)) } };
            more?.Invoke(normal);
            Styles.Add(normal);
            foreach (var state in new[] { ":pointerover", ":pressed" })
                Styles.Add(new Style(x => x.OfType<Button>().Class(kind).Class(state).Template().OfType<ContentPresenter>()) { Setters = { new Setter(ContentPresenter.BackgroundProperty, over), new Setter(ContentPresenter.ForegroundProperty, ink) } });
        }
        Button("keep", Yuzu, YuzuLit, Ink, new(14, 10), s => { s.Setters.Add(new Setter(FontWeightProperty, FontWeight.Bold)); s.Setters.Add(new Setter(FontSizeProperty, 15d)); s.Setters.Add(new Setter(CornerRadiusProperty, new CornerRadius(8))); s.Setters.Add(new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center)); });
        Button("copy", Clear, Lit, Ink, new(12, 10, 12, 9), s => { s.Setters.Add(new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Stretch)); s.Setters.Add(new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)); s.Setters.Add(new Setter(CornerRadiusProperty, new CornerRadius(8))); });
        Button("plain", Clear, Lit, Muted, new(6, 3), s => s.Setters.Add(new Setter(FontSizeProperty, 13d)));
        Styles.Add(new Style(x => x.OfType<Button>().Class("light")) { Setters = { new Setter(ForegroundProperty, Yuzu), new Setter(FontSizeProperty, 15d), new Setter(FontWeightProperty, FontWeight.Bold) } });
    }
}
