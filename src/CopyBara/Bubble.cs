using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace CopyBara;

/// <summary>What the capybara reads out: all of a note, in a speech bubble of its own, so the pile stays as it is.</summary>
public class Bubble : Window
{
    const double Wide = 360, Tail = 16, Pad = 16;
    static readonly IBrush Ink = Brush.Parse("#17302F"), Paper = Brush.Parse("#FFFDF6");
    readonly TextBlock words;
    readonly ScrollViewer scroll;
    readonly Shape shape = new();

    public Bubble(string text)
    {
        Title = "CopyBara reads";
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        (Topmost, ShowInTaskbar, ShowActivated, CanResize) = (true, false, false, false);
        WindowStartupLocation = WindowStartupLocation.Manual;
        words = new TextBlock { Text = text, Foreground = Ink, TextWrapping = TextWrapping.Wrap, LineHeight = 21, FontSize = 15 };
        scroll = new ScrollViewer { Content = words, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Content = new Panel { Children = { shape, scroll } };
    }

    public string Text => words.Text ?? "";

    /// <summary>Above the capybara if there's room, otherwise beside it. All in pixels.</summary>
    /// <param name="at">The window the capybara is in.</param>
    /// <param name="face">Where its face is in that window.</param>
    public void PlaceBy(PixelRect at, PixelPoint face, PixelRect area, double scaling)
    {
        words.Measure(new Size(Wide - 2 * Pad - 2, double.PositiveInfinity));
        var needs = words.DesiredSize.Height + 2 * Pad;
        var above = (at.Y - area.Y) / scaling - 8;
        Side side;
        double w, h;
        PixelPoint to;
        if (above >= Math.Min(needs + Tail, 220))
        {
            (side, w, h) = (Side.Below, Wide, Math.Min(needs + Tail, above));
            to = new(at.Right - Px(w), at.Y - Px(h));
        }
        else
        {
            var left = at.X - area.X >= Px(Wide + Tail);
            (side, w, h) = (left ? Side.Right : Side.Left, Wide + Tail, Math.Min(needs, area.Height / scaling - 16));
            to = new(left ? at.X - Px(w) : at.Right, face.Y - Px(h / 3));
        }
        to = new(Math.Clamp(to.X, area.X, Math.Max(area.X, area.Right - Px(w))), Math.Clamp(to.Y, area.Y, Math.Max(area.Y, area.Bottom - Px(h))));
        scroll.Margin = new Thickness(Pad + (side == Side.Left ? Tail : 0), Pad, Pad + (side == Side.Right ? Tail : 0), Pad + (side == Side.Below ? Tail : 0));
        shape.Point(side, side == Side.Below ? (face.X - to.X) / scaling : (face.Y - to.Y) / scaling);
        (Width, Height) = (w, h);
        Position = to;

        int Px(double size) => (int)Math.Round(size * scaling);
    }

    enum Side { Below, Left, Right }

    class Shape : Control
    {
        Side side;
        double at;
        public void Point(Side side, double at) { (this.side, this.at) = (side, at); InvalidateVisual(); }

        public override void Render(DrawingContext g)
        {
            var box = new Rect(Bounds.Size).Deflate(1);
            box = side switch { Side.Below => box.WithHeight(box.Height - Tail), Side.Right => box.WithWidth(box.Width - Tail), _ => new(box.X + Tail, box.Y, box.Width - Tail, box.Height) };
            var most = (side == Side.Below ? box.Right : box.Bottom) - 30;
            var a = Math.Clamp(at, 30, Math.Max(30, most));
            // The tail reaches a little into the box, so the two become one outline.
            Point[] tail = side switch
            {
                Side.Below => [new(a - 12, box.Bottom - 2), new(a + 2, box.Bottom + Tail - 1), new(a + 12, box.Bottom - 2)],
                Side.Right => [new(box.Right - 2, a - 12), new(box.Right + Tail - 1, a + 2), new(box.Right - 2, a + 12)],
                _ => [new(box.X + 2, a - 12), new(box.X - Tail + 1, a + 2), new(box.X + 2, a + 12)],
            };
            var one = new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(box, 16, 16), new PolylineGeometry(tail, true));
            g.DrawGeometry(Paper, new Pen(Ink, 2, lineJoin: PenLineJoin.Round), one);
        }
    }
}
