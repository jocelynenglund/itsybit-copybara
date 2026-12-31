using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace CopyBara;

/// <summary>A capybara lying down with your notes on its back. An outline while it rests, in colour when it has risen onto the pile.</summary>
public class Capybara : Control
{
    // Drawn on a 240 × 124 sheet, with its feet on the bottom edge.
    const string Body = "M22 74 C20 64 24 55 36 51 C48 46 58 41 70 37 C82 33 96 35 106 44 C114 51 124 55 138 55 C184 55 216 72 218 122 L58 122 C50 122 50 113 58 112 C68 111 68 105 60 101 C52 98 38 100 30 96 C23 92 22 84 22 74 Z";
    const string Snout = "M22 74 C20 64 24 55 36 51 C44 48 50 54 51 66 C52 82 48 98 38 99 C27 98 22 88 22 74 Z";
    const string Ear = "M88 39 C84 28 90 21 98 23 C106 25 107 36 101 43 Z";
    static readonly Geometry[] Face = [.. new[] { "M66 59 c4 4 10 4 14 0", "M30 64 c1 -3 4 -3 5 0", "M36 86 c6 3 14 2 20 -4", "M178 121 C172 104 184 92 200 93" }.Select(Geometry.Parse)];
    static readonly Geometry BodyShape = Geometry.Parse(Body), SnoutShape = Geometry.Parse(Snout), EarLine = Geometry.Parse(Ear);
    static readonly Color Ink = Color.Parse("#3B2414");
    static readonly IBrush Fur = B("#A9713F"), Dark = B("#7F4F2A"), Yuzu = B("#F6C62F"), Leaf = B("#4E8B3A"), Halo = B("#000000", .38), White = Brushes.White;
    static readonly IBrush[] Notes = [B("#FFFDF6"), B("#FFE08A"), B("#FFFDF6"), B("#F7B6A6"), B("#FFFDF6")];
    static IBrush B(string c, double o = 1) => new SolidColorBrush(Color.Parse(c), o);
    const double Scale = .72;
    public const double W = 176, H = 124 * Scale;

    int count;
    double colour, hop;
    readonly DispatcherTimer timer;

    public Capybara()
    {
        (Width, Height) = (W, H);
        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => { hop += .04; if (hop >= 1) { hop = 0; timer!.Stop(); } InvalidateVisual(); });
        timer.Stop();
    }

    /// <summary>The notes on its back, five at most.</summary>
    public int Count { get => count; set { count = value; InvalidateVisual(); } }
    /// <summary>0: only the outline. 1: in colour.</summary>
    public double Colour { get => colour; set { if (colour == value) return; colour = value; InvalidateVisual(); } }

    /// <summary>The yuzu hops when you keep or copy something.</summary>
    public void Hop() { hop = .01; timer.Start(); }

    public override void Render(DrawingContext g)
    {
        g.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // so all of it can be pointed at
        using var _ = g.PushTransform(Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation((W - 240 * Scale) / 2, 0));
        var up = Math.Sin(hop * Math.PI) * 12;
        var leaf = Geometry.Parse(FormattableString.Invariant($"M78 {19 - up} c2 -7 9 -8 13 -6 c-2 5 -8 8 -13 6 Z"));

        void Draw(Func<IBrush, IBrush?> fill, IPen? pen)
        {
            for (var i = 0; i < Math.Min(count, 5); i++)
                using (g.PushTransform(Matrix.CreateRotation(new[] { -4, 5, -2, 6, -5 }[i] * Math.PI / 180) * Matrix.CreateTranslation(160 + new[] { 0, 4, -3, 2, -2 }[i], 57 - i * 9)))
                    g.DrawRectangle(fill(Notes[i]), pen, new Rect(-27, -7, 54, 9), 2, 2);
            g.DrawGeometry(fill(Dark), pen, EarLine);
            g.DrawGeometry(fill(Fur), pen, BodyShape);
            g.DrawGeometry(fill(Dark), pen, SnoutShape);
            g.DrawEllipse(fill(Yuzu), pen, new Point(78, 28 - up), 11, 10);
            g.DrawGeometry(fill(Leaf), pen, leaf);
            foreach (var line in Face) g.DrawGeometry(null, pen, line);
        }
        Pen Line(IBrush b, double w) => new(b, w, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        // A white line with a dark edge shows on any background.
        Draw(_ => null, Line(Halo, 6.5));
        if (colour > 0) using (g.PushOpacity(colour)) Draw(b => b, null);
        Draw(_ => null, Line(new SolidColorBrush(Mix(Colors.White, Ink, colour)), 2.8));
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
