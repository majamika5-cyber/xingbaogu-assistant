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

enum CookingPage { Other, Recipe, FreeCooking, Dialogue, StarOrders }

static class ScreenVision
{
    public static readonly Size Reference = new(720, 405);

    public static Bitmap Normalize(Image frame) => Normalize(frame, new Rectangle(Point.Empty, frame.Size));

    public static Bitmap Normalize(Image frame, Rectangle sourceArea)
    {
        var scaled = new Bitmap(Reference.Width, Reference.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(scaled);
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        graphics.DrawImage(frame, new Rectangle(Point.Empty, Reference), sourceArea, GraphicsUnit.Pixel);
        return scaled;
    }

    public static Rectangle FindViewport(Bitmap preview, Size source)
    {
        var full = new Rectangle(Point.Empty, source);
        // Look for symmetric black bars before using a centered 16:9 crop.
        double scale = Math.Min(source.Width / 16.0, source.Height / 9.0);
        int width = (int)Math.Round(scale * 16);
        int height = (int)Math.Round(scale * 9);
        bool vertical = source.Width - width > source.Height - height;
        int dimension = vertical ? Reference.Width : Reference.Height;
        int inset = vertical ? (source.Width - width) * dimension / (2 * source.Width)
            : (source.Height - height) * dimension / (2 * source.Height);
        if (inset < 8 || !HasDarkBar(preview, vertical, inset, false) || !HasDarkBar(preview, vertical, inset, true))
            return full;

        return new Rectangle((source.Width - width) / 2, (source.Height - height) / 2, width, height);
    }

    private static bool HasDarkBar(Bitmap frame, bool vertical, int inset, bool farEdge)
    {
        int length = vertical ? frame.Width : frame.Height;
        int breadth = vertical ? frame.Height : frame.Width;
        int bar = inset / 2;
        int content = inset + Math.Max(6, inset / 5);
        if (farEdge)
        {
            bar = length - 1 - bar;
            content = length - 1 - content;
        }

        int litContent = 0;
        for (int i = 1; i <= 7; i++)
        {
            int cross = breadth * i / 8;
            if (!IsDark(vertical ? frame.GetPixel(bar, cross) : frame.GetPixel(cross, bar)))
                return false;
            if (!IsDark(vertical ? frame.GetPixel(content, cross) : frame.GetPixel(cross, content)))
                litContent++;
        }
        return litContent >= 3;
    }

    public static bool LooksBlank(Bitmap frame)
    {
        for (int y = 1; y <= 4; y++)
        for (int x = 1; x <= 6; x++)
            if (!IsDark(frame.GetPixel(frame.Width * x / 7, frame.Height * y / 5)))
                return false;
        return true;
    }

    private static bool IsDark(Color pixel) => Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) <= 24;

    private static readonly Point[] SearchOffsets =
    [
        new(0, 0), new(-4, 0), new(4, 0), new(0, -4), new(0, 4),
        new(-4, -4), new(4, -4), new(-4, 4), new(4, 4),
        new(-8, 0), new(8, 0), new(-8, -4), new(8, -4), new(-8, 4), new(8, 4)
    ];

    private static readonly Point[] SampleOffsets =
        [new(0, 0), new(-2, 0), new(2, 0), new(0, -2), new(0, 2), new(-2, -2), new(2, 2)];

    public static CookingPage Detect(Bitmap frame, out (int Ribbon, int Panel, int Slots, int FreePanel) clues, out Point offset)
    {
        offset = Point.Empty;
        var page = DetectAt(frame, Point.Empty, useNeighborhood: false, out clues);
        if (page != CookingPage.Other)
            return page;

        foreach (Point probe in SearchOffsets)
        {
            page = DetectAt(frame, probe, useNeighborhood: true, out var nearbyClues);
            if (page == CookingPage.Other)
                continue;

            clues = nearbyClues;
            offset = probe;
            return page;
        }
        return CookingPage.Other;
    }

    private static CookingPage DetectAt(Bitmap frame, Point offset, bool useNeighborhood,
        out (int Ribbon, int Panel, int Slots, int FreePanel) clues)
    {
        var ribbon = CountMatches(frame, Color.FromArgb(90, 170, 175), 27, offset, useNeighborhood,
            (68, 15), (130, 14), (160, 25), (188, 16), (214, 28));
        var panel = CountMatches(frame, Color.FromArgb(218, 216, 197), 24, offset, useNeighborhood,
            (26, 238), (205, 237), (207, 300));
        clues = (ribbon, panel, -1, -1);
        if (panel < 2)
            return CookingPage.Other;

        var slots = CountMatches(frame, Color.FromArgb(203, 192, 159), 30, offset, useNeighborhood,
            (24, 64), (79, 64), (115, 65), (205, 70));
        clues.Slots = slots;
        if (ribbon >= 4 && slots >= 3)
            return CookingPage.Recipe;

        var freePanel = CountMatches(frame, Color.FromArgb(218, 216, 197), 20, offset, useNeighborhood,
            (46, 57), (139, 57), (79, 64), (115, 65), (205, 70));
        clues.FreePanel = freePanel;
        return ribbon < 3 && freePanel >= 4 ? CookingPage.FreeCooking : CookingPage.Other;
    }

    private static int CountMatches(Bitmap frame, Color expected, int tolerance, Point offset, bool useNeighborhood,
        params (int X, int Y)[] points)
    {
        int count = 0;
        foreach (var (x, y) in points)
        {
            int probeX = x + offset.X;
            int probeY = y + offset.Y;
            if (useNeighborhood
                ? NeighborhoodMatches(frame, probeX, probeY, expected, tolerance)
                : Matches(frame.GetPixel(probeX, probeY), expected, tolerance))
                count++;
        }
        return count;
    }

    private static bool NeighborhoodMatches(Bitmap frame, int x, int y, Color expected, int tolerance)
    {
        int matches = 0;
        foreach (Point sample in SampleOffsets)
            if (Matches(frame.GetPixel(x + sample.X, y + sample.Y), expected, tolerance) && ++matches >= 4)
                return true;
        return false;
    }

    private static bool Matches(Color pixel, Color expected, int tolerance) =>
        Math.Abs(pixel.R - expected.R) <= tolerance &&
        Math.Abs(pixel.G - expected.G) <= tolerance &&
        Math.Abs(pixel.B - expected.B) <= tolerance;

    // Whole-title mask verified against the recording. Other titles go through OCR.
    private static readonly byte[] CountryPorridge = Convert.FromBase64String("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAGAAAAAAAAAAAAAAAAAAzw93n2AAAAAAAAAAAAAAAAAMex9+HfAAAAAAAAAAAAAAAAwP+wlmGPAAAAAAAAAAAAAAAAwH/w93DmAAAAAAAAAAAAAAAAADyzZvjvAAAAAAAAAAAAAAAAAA/z/5svAAAAAAAAAAAAAAAAwP/z/3tnAAAAAAAAAAAAAAAAwP+BYXvvAAAAAAAAAAAAAAAAAODxZ+GfAAAAAAAAAAAAAAAAAPCAYeCfAAAAAAAAAAAAAAAAAD+AZ+DGAAAAAAAAAAAAAAAA4A/wdzjmAAAAAAAAAAAAAAAAwAAQcAAGAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");

    private const int TitleWidth = 144;
    private const int TitleHeight = 21;

    public static byte[] ReadTitleMask(Bitmap frame, Point offset)
    {
        var mask = new byte[(TitleWidth * TitleHeight + 7) / 8];
        for (int y = 0; y < TitleHeight; y++)
        for (int x = 0; x < TitleWidth; x++)
        {
            int index = y * TitleWidth + x;
            if (frame.GetPixel(73 + offset.X + x, 21 + offset.Y + y).R >= 170)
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

    public static byte[] ReadTitleImage(Image source, Rectangle viewport, Point offset, bool softerContrast = false)
    {
        const int scale = 4;
        const int border = 14;
        int width = TitleWidth * scale;
        int height = TitleHeight * scale;
        float scaleX = (float)viewport.Width / Reference.Width;
        float scaleY = (float)viewport.Height / Reference.Height;
        int padding = softerContrast ? 4 : 0;
        var sourceArea = new RectangleF(
            viewport.X + (73 + offset.X - padding) * scaleX,
            viewport.Y + (21 + offset.Y - padding) * scaleY,
            (TitleWidth + padding * 2) * scaleX,
            (TitleHeight + padding * 2) * scaleY);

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

    public static bool IsGameTitle(string title) => title.Contains("星布谷地") ||
        title.Contains("Petit Planet", StringComparison.OrdinalIgnoreCase);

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
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int capacity);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref NativePoint point);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);
}
