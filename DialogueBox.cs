using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Cookbook;

readonly record struct DialogueBox(Rectangle Label, int Right)
{
    private static bool Paper(Color c) => c.R >= 211 && c.G >= 205 && c.B >= 171 &&
        Math.Abs(c.R - c.G) < 19 && c.R - c.B is >= 5 and <= 50;

    public static DialogueBox? Locate(Bitmap frame) => Locate(frame, out _);

    public static DialogueBox? Locate(Bitmap frame, out string evidence)
    {
        // Positions below are in the shared 720 × 405 reference frame.
        int hits = 0;
        for (int x = 270; x <= 450; x += 30)
        for (int y = 312; y <= 378; y += 11)
            if (Paper(frame.GetPixel(x, y)))
                hits++;
        evidence = $"paper={hits}/49(min 33)";
        if (hits < 33)
            return null;

        int left = 0, right = 0;
        for (int y = 323; y <= 353; y += 10)
        {
            int a = 122, b = 598;
            while (a < 260 && !Paper(frame.GetPixel(a, y))) a++;
            while (b > 460 && !Paper(frame.GetPixel(b, y))) b--;
            left += a;
            right += b;
        }
        left /= 4;
        right /= 4;
        evidence += $" edges={left},{right}";
        if (left is < 128 or > 248 || Math.Abs(left + right - 720) > 26)
            return null;

        Span<int> edges = stackalloc int[5];
        for (int i = 0; i < edges.Length; i++)
        {
            int edge = 305;
            while (edge > 250 && Paper(frame.GetPixel(300 + i * 30, edge - 1))) edge--;
            edges[i] = edge;
        }
        edges.Sort();
        int top = edges[2];
        evidence += $" top={top}";
        if (top is < 256 or > 303)
            return null;

        // The small name badge overlaps the upper left edge of the speech bubble.
        int ink = 0, colored = 0;
        for (int y = top - 7; y <= top + 11; y++)
        for (int x = left + 20; x < left + 70; x++)
        {
            Color c = frame.GetPixel(x, y);
            if (c.G < 136 && c.R < 160) ink++;
            if (c.R >= 160 && Math.Max(c.R, c.G) - c.B > 36) colored++;
        }
        evidence += $" ink={ink} color={colored}";
        if (ink < 12 || (colored < 75 && ink > 600))
            return null;
        return new DialogueBox(new Rectangle(left + 20, top - 7, 80, 20), right);
    }

    public byte[] NameImage(Bitmap source, Rectangle viewport, int verticalOffset = 0)
    {
        float sx = viewport.Width / 720f;
        float sy = viewport.Height / 405f;
        var area = new RectangleF(viewport.X + Label.X * sx, viewport.Y + (Label.Y + verticalOffset) * sy,
            Label.Width * sx, Label.Height * sy);
        using var bitmap = new Bitmap(352, 112);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, new Rectangle(16, 16, 320, 80), area, GraphicsUnit.Pixel);
        }
        for (int y = 16; y < 96; y++)
        for (int x = 16; x < 336; x++)
        {
            var c = bitmap.GetPixel(x, y);
            int value = Math.Clamp((c.G - 112) * 5, 0, 255);
            bitmap.SetPixel(x, y, Color.FromArgb(value, value, value));
        }
        // Exclude scenery following the last character of a short name.
        int blank = 0;
        for (int x = 100; x < 336; x++)
        {
            bool ink = false;
            for (int y = 28; y < 87 && !ink; y++)
                ink = bitmap.GetPixel(x, y).R < 120;
            blank = ink ? 0 : blank + 1;
            if (blank < 28) continue;
            using var g = Graphics.FromImage(bitmap);
            g.FillRectangle(Brushes.White, x, 0, 352 - x, 112);
            break;
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
