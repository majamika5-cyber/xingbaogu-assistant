using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Cookbook;

enum CookingPage { Other, Recipe, FreeCooking }

static class ScreenVision
{
    public static readonly Size Reference = new(720, 405);

    public static Bitmap Normalize(Image frame)
    {
        var scaled = new Bitmap(Reference.Width, Reference.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(scaled);
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        graphics.DrawImage(frame, new Rectangle(Point.Empty, Reference));
        return scaled;
    }

    public static CookingPage Detect(Bitmap frame)
    {
        var ribbon = CountMatches(frame, Color.FromArgb(90, 170, 175), 27,
            (68, 15), (130, 14), (160, 25), (188, 16), (214, 28));
        var panel = CountMatches(frame, Color.FromArgb(218, 216, 197), 24,
            (26, 238), (205, 237), (207, 300));
        if (panel < 2)
            return CookingPage.Other;

        var slots = CountMatches(frame, Color.FromArgb(203, 192, 159), 30,
            (24, 64), (79, 64), (115, 65), (205, 70));
        if (ribbon >= 4 && slots >= 3)
            return CookingPage.Recipe;

        var freePanel = CountMatches(frame, Color.FromArgb(218, 216, 197), 20,
            (46, 57), (139, 57), (79, 64), (115, 65), (205, 70));
        return ribbon < 3 && freePanel >= 4 ? CookingPage.FreeCooking : CookingPage.Other;
    }

    private static int CountMatches(Bitmap frame, Color expected, int tolerance, params (int X, int Y)[] points)
    {
        int count = 0;
        foreach (var (x, y) in points)
        {
            var pixel = frame.GetPixel(x, y);
            if (Math.Abs(pixel.R - expected.R) <= tolerance &&
                Math.Abs(pixel.G - expected.G) <= tolerance &&
                Math.Abs(pixel.B - expected.B) <= tolerance)
                count++;
        }
        return count;
    }

    // Whole-title mask verified against the recording. Other titles go through OCR.
    private static readonly byte[] CountryPorridge = Convert.FromBase64String("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAGAAAAAAAAAAAAAAAAAAzw93n2AAAAAAAAAAAAAAAAAMex9+HfAAAAAAAAAAAAAAAAwP+wlmGPAAAAAAAAAAAAAAAAwH/w93DmAAAAAAAAAAAAAAAAADyzZvjvAAAAAAAAAAAAAAAAAA/z/5svAAAAAAAAAAAAAAAAwP/z/3tnAAAAAAAAAAAAAAAAwP+BYXvvAAAAAAAAAAAAAAAAAODxZ+GfAAAAAAAAAAAAAAAAAPCAYeCfAAAAAAAAAAAAAAAAAD+AZ+DGAAAAAAAAAAAAAAAA4A/wdzjmAAAAAAAAAAAAAAAAwAAQcAAGAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");

    private const int TitleWidth = 144;
    private const int TitleHeight = 21;

    public static byte[] ReadTitleMask(Bitmap frame)
    {
        var mask = new byte[(TitleWidth * TitleHeight + 7) / 8];
        for (int y = 0; y < TitleHeight; y++)
        for (int x = 0; x < TitleWidth; x++)
        {
            int index = y * TitleWidth + x;
            if (frame.GetPixel(73 + x, 21 + y).R >= 170)
                mask[index / 8] |= (byte)(1 << (index % 8));
        }
        return mask;
    }

    public static bool SimilarTitles(byte[] first, byte[] second)
    {
        const int allowedPixelChanges = 12;
        int difference = 0;
        for (int i = 0; i < first.Length; i++)
        {
            difference += BitOperations.PopCount((uint)(first[i] ^ second[i]));
            if (difference > allowedPixelChanges)
                return false;
        }
        return true;
    }

    public static string? MatchKnownTitle(byte[] mask)
    {
        var ink = new HashSet<(int X, int Y)>();
        var reference = new List<(int X, int Y)>();
        for (int index = 0; index < TitleWidth * TitleHeight; index++)
        {
            var point = (index % TitleWidth, index / TitleWidth);
            int bit = 1 << (index % 8);
            if ((mask[index / 8] & bit) != 0)
                ink.Add(point);
            if ((CountryPorridge[index / 8] & bit) != 0)
                reference.Add(point);
        }
        for (int dy = -2; dy <= 2; dy++)
        for (int dx = -3; dx <= 3; dx++)
        {
            int overlap = reference.Count(point => ink.Contains((point.X + dx, point.Y + dy)));
            int union = ink.Count + reference.Count - overlap;
            if (overlap >= union * 0.84)
                return "乡野粥";
        }
        return null;
    }

    public static byte[] ReadTitleImage(Image source, bool softerContrast = false)
    {
        const int scale = 4;
        const int border = 14;
        int width = TitleWidth * scale;
        int height = TitleHeight * scale;
        float scaleX = (float)source.Width / Reference.Width;
        float scaleY = (float)source.Height / Reference.Height;
        var sourceArea = new RectangleF(73 * scaleX, 21 * scaleY, TitleWidth * scaleX, TitleHeight * scaleY);

        using var title = new Bitmap(width + border * 2, height + border * 2, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(title))
        {
            graphics.Clear(Color.White);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, new RectangleF(border, border, width, height), sourceArea, GraphicsUnit.Pixel);
        }

        for (int y = border; y < border + height; y++)
        for (int x = border; x < border + width; x++)
        {
            int red = title.GetPixel(x, y).R;
            int value = Math.Clamp(softerContrast ? (195 - red) * 3 : (175 - red) * 8, 0, 255);
            title.SetPixel(x, y, Color.FromArgb(value, value, value));
        }

        using var stream = new MemoryStream();
        title.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}

sealed record WindowChoice(nint Handle, string Title)
{
    public override string ToString() => Title;
}

static class GameWindow
{
    public static IReadOnlyList<WindowChoice> List()
    {
        var windows = new List<WindowChoice>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd))
                return true;
            GetWindowThreadProcessId(hwnd, out uint process);
            if (process == Environment.ProcessId)
                return true;

            var caption = new StringBuilder(512);
            if (GetWindowText(hwnd, caption, caption.Capacity) > 0 && !string.IsNullOrWhiteSpace(caption.ToString()))
                windows.Add(new WindowChoice(hwnd, caption.ToString()));
            return true;
        }, 0);
        return windows.OrderBy(window => window.Title).ToArray();
    }

    public static Rectangle Bounds(nint hwnd)
    {
        if (!GetClientRect(hwnd, out var rect))
            return Rectangle.Empty;
        var origin = new NativePoint();
        if (!ClientToScreen(hwnd, ref origin))
            return Rectangle.Empty;
        return new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
    }

    public static Bitmap Capture(Rectangle bounds)
    {
        var screen = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(screen);
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return screen;
        }
        catch
        {
            screen.Dispose();
            throw;
        }
    }

    public static void KeepOverlayInactive(nint hwnd)
    {
        const int extendedStyle = -20;
        const int noActivate = 0x08000000;
        SetWindowLong(hwnd, extendedStyle, GetWindowLong(hwnd, extendedStyle) | noActivate);
    }

    public static void PlaceOverlay(nint hwnd, int x, int y)
    {
        if (!SetWindowPos(hwnd, -1, x, y, 0, 0, 0x0011))
            throw new Win32Exception();
    }

    private delegate bool EnumWindowProc(nint hwnd, nint userData);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowProc callback, nint userData);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int capacity);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref NativePoint point);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);
}




