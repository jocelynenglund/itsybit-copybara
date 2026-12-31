using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;
using Xunit;

namespace CopyBara.Tests;

/// <summary>The pictures on the download page: the real widget with a made-up pile, on the page's own colour.</summary>
[Collection("Screen")] // one at a time: they share the app
public class PagePictures
{
    class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 31, 9, 30, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [Fact]
    public async Task The_pile_and_its_speech_bubble()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var session = WidgetTests.Screen;
        try
        {
            await session.Dispatch(async () =>
            {
                var storage = new Storage(dir);
                void Put(int n, string kind, byte[] what, string? name, string? about = null, string[]? tags = null, DateOnly? by = null) =>
                    storage.Send(new Guid(n, 0, 0, new byte[8]), new SentNote(kind, what, null! /* as if you kept it yourself */, name, about, tags, by));
                Put(1, Pile.Picture, Yuzu(), "Cover for the invitation", tags: ["party"]);
                Put(2, Pile.Text, Encoding.UTF8.GetBytes("Dear all,\n\nThe hot spring opens on Saturday at three. Bring a towel, a yuzu and one good story.\n\nThere's room for everyone who sits still. Tell us by Thursday if you're coming, so we can warm enough water."),
                    "Party invitation", "Send it to the whole pond", ["party"], new DateOnly(2027, 1, 7));
                var w = new Widget(storage, new Clock()) { Background = Brush.Parse("#D3E9DF") };
                w.Show(); w.Raise();
                for (var i = 0; i < 200 && !(w.Risen && w.Showing.Count() == 2); i++) await Task.Delay(10);
                w.UpdateLayout();
                Assert.Equal(2, w.Showing.Count());
                w.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Read all of it").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var bubble = Assert.Single(w.OwnedWindows.OfType<Bubble>());
                bubble.Background = w.Background; bubble.UpdateLayout(); w.UpdateLayout();
                if (Environment.GetEnvironmentVariable("SHOTS") is { } to)
                {
                    Directory.CreateDirectory(to);
                    foreach (var (window, name) in new (Window, string)[] { (w, "page-pile"), (bubble, "page-bubble") })
                    {
                        window.SetRenderScaling(2);
                        using var shot = new MemoryStream();
                        window.CaptureRenderedFrame()!.Save(shot, new PngBitmapEncoderOptions());
                        using var all = SKBitmap.Decode(shot.ToArray());
                        // The window is as tall as the screen; only the pile at the bottom shows.
                        var high = window == w ? (int)(w.High * 2) : all.Height;
                        using var part = new SKBitmap();
                        Assert.True(all.ExtractSubset(part, new SKRectI(0, all.Height - high, all.Width, all.Height)));
                        using var png = SKImage.FromBitmap(part).Encode(SKEncodedImageFormat.Png, 100);
                        File.WriteAllBytes(Path.Combine(to, name + ".png"), png.ToArray());
                    }
                }
                w.Close();
                return true;
            }, CancellationToken.None);
        }
        finally { Directory.Delete(dir, true); }
    }

    static byte[] Yuzu()
    {
        using var picture = new SKBitmap(560, 240);
        using var g = new SKCanvas(picture);
        using var paint = new SKPaint { IsAntialias = true };
        void Dot(uint colour, float x, float y, float r) { paint.Color = new SKColor(colour); g.DrawCircle(x, y, r, paint); }
        g.Clear(new SKColor(0xFF17616B));
        Dot(0xFF2C7F87, 280, 330, 250); Dot(0xFF4E9AA0, 280, 370, 220);
        foreach (var (x, y, r) in new[] { (120f, 130f, 44f), (285f, 105f, 62f), (450f, 140f, 38f) }) { Dot(0xFFF6C62F, x, y, r); Dot(0xFFFFE38A, x - r * .3f, y - r * .35f, r * .22f); }
        using var png = SKImage.FromBitmap(picture).Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
