using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Int32Rect = System.Windows.Int32Rect;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Cookbook;

sealed class TrayArt : IDisposable
{
    private readonly Icon icon;
    public Icon Icon => icon;

    public TrayArt()
    {
        using var bitmap = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var navy = new SolidBrush(Color.FromArgb(31, 48, 73));
        using var mint = new SolidBrush(Color.FromArgb(156, 225, 204));
        using var cream = new SolidBrush(Color.FromArgb(255, 244, 220));
        using var gold = new SolidBrush(Color.FromArgb(255, 198, 114));
        graphics.FillEllipse(navy, 2, 2, 60, 60);
        graphics.FillEllipse(mint, 12, 14, 40, 37);
        graphics.FillEllipse(navy, 10, 14, 43, 26);
        graphics.FillEllipse(cream, 27, 29, 11, 22);
        graphics.FillEllipse(cream, 17, 19, 30, 20);
        graphics.FillPolygon(gold, [new Point(48, 8), new Point(50, 13), new Point(55, 15),
            new Point(50, 17), new Point(48, 22), new Point(46, 17), new Point(41, 15), new Point(46, 13)]);
        nint handle = bitmap.GetHicon();
        using var temporary = Icon.FromHandle(handle);
        icon = (Icon)temporary.Clone();
        DestroyIcon(handle);
    }

    public BitmapSource Image => Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
    public void Dispose() => icon.Dispose();

    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint handle);
}

