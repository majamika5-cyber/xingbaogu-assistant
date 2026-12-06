using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;

namespace Cookbook;

static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--verify-frame"])
            return VerifyFrame();

        using var instance = new Mutex(true, "Local\\ApricotMushroomCookbook", out bool firstInstance);
        if (!firstInstance)
        {
            MessageBox.Show("杏鲍菇助手已在运行，请从系统托盘打开。", "杏鲍菇助手");
            return 0;
        }

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var settings = DesktopSettings.Load();
        using var assistant = new Assistant(settings);
        assistant.ShowLauncher();
        return application.Run();
    }

    private static int VerifyFrame()
    {
        // Internal offline check. The image is read from stdin so recordings need not be copied.
        using var input = new MemoryStream();
        Console.OpenStandardInput().CopyTo(input);
        input.Position = 0;
        using var original = Image.FromStream(input);
        using var preview = ScreenVision.Normalize(original);
        Rectangle viewport = ScreenVision.FindViewport(preview, original.Size);
        using var cropped = viewport.Size == original.Size ? null : ScreenVision.Normalize(original, viewport);
        Bitmap frame = cropped ?? preview;
        var page = ScreenVision.Detect(frame, out _, out Point offset);
        Console.WriteLine(page);
        if (page != CookingPage.Recipe)
            return 0;

        using var reader = new TitleReader();
        try
        {
            string title = ScreenVision.MatchKnownTitle(ScreenVision.ReadTitleMask(frame, offset))
                ?? reader.ReadAsync(ScreenVision.ReadTitleImage(original, viewport, offset)).GetAwaiter().GetResult();
            Console.WriteLine(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(title)));
            var book = new RecipeBook();
            book.Reload();
            Console.WriteLine(book.Find(title) is null ? "Unmatched" : "Matched");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}

sealed class Assistant : IDisposable
{
    private readonly RecipeBook book = new();
    private readonly CookingDiagnostics diagnostics = new();
    private DateTime nextVisionLog;
    private readonly TrayArt art = new();
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ToolStripMenuItem stopAction;
    private readonly LauncherWindow launcher;
    private readonly RecipeOverlay overlay = new();
    private readonly TitleReader reader = new();
    private readonly DispatcherTimer timer;
    private nint target;
    private readonly CookingPageTracker cookPages = new();
    private readonly RecipeTitleTracker recipeTitles = new();
    private bool reading;
    private bool stopped;
    private byte[]? lastReadTitle;
    private int titleReadAttempts;
    private DateTime lastReadAt;
    private string currentTitle = "";
    private string? readError;

    public Assistant(DesktopSettings settings)
    {
        book.Reload();
        launcher = new LauncherWindow(book, art, Start, Stop, settings, diagnostics);
        diagnostics.Record("助手启动");
        launcher.Closing += (_, eventArgs) =>
        {
            if (stopped)
                return;
            eventArgs.Cancel = true;
            switch (launcher.AskClose())
            {
                case CloseChoice.Tray:
                    launcher.SaveWindowSize();
                    launcher.Hide();
                    break;
                case CloseChoice.Exit:
                    launcher.Dispatcher.InvokeAsync(Exit);
                    break;
            }
        };
        tray = new Forms.NotifyIcon { Icon = art.Icon, Text = "杏鲍菇助手 · 待命", Visible = true };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开杏鲍菇助手", null, (_, _) => ShowLauncher());
        stopAction = new Forms.ToolStripMenuItem("停止识别", null, (_, _) => Stop()) { Enabled = false };
        menu.Items.Add(stopAction);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => Exit());
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                ShowLauncher();
        };
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += OnTick;
    }

    public void ShowLauncher()
    {
        ResetView();
        launcher.RefreshWindows();
        launcher.Show();
        if (launcher.WindowState == WindowState.Minimized)
            launcher.WindowState = WindowState.Normal;
        launcher.Activate();
    }

    private void Start(WindowChoice window)
    {
        if (!GameWindow.IsWindow(window.Handle))
        {
            diagnostics.Record("启动失败：所选窗口已关闭");
            launcher.SetStatus("游戏窗口已关闭，请刷新后重新选择。");
            return;
        }
        ResetView();
        target = window.Handle;
        nextVisionLog = DateTime.MinValue;
        diagnostics.State("开始烹饪识别");
        stopAction.Enabled = true;
        tray.Text = "杏鲍菇助手 · 烹饪识别";
        book.Reload();
        launcher.SaveWindowSize();
        launcher.WindowState = WindowState.Minimized;
        GameWindow.SetForegroundWindow(target);
        launcher.SetStatus("烹饪识别已开启 · 切回游戏后开始");
        timer.Start();
    }

    private void Stop()
    {
        diagnostics.State("停止识别");
        timer.Stop();
        target = 0;
        ResetView();
        if (!reading)
            reader.Dispose();
        stopAction.Enabled = false;
        tray.Text = "杏鲍菇助手 · 待命";
        launcher.SetStatus("待命 · 选择烹饪开始识别");
    }

    private void ResetView()
    {
        cookPages.Reset();
        ChangePage();
    }

    private void ChangePage()
    {
        if (overlay.IsVisible)
            diagnostics.State("问号覆盖层已隐藏", "overlay");
        overlay.Clear();
        recipeTitles.Reset();
        lastReadTitle = null;
        titleReadAttempts = 0;
        currentTitle = "";
        readError = null;
        if (cookPages.ActivePage == CookingPage.FreeCooking)
        {
            overlay.UpdateFreeMenu(book.Entries.Where(recipe => recipe.Mode == "自由烹饪"), book.Error);
            launcher.SetStatus("已识别 · 自由烹饪");
        }
        else if (cookPages.ActivePage == CookingPage.Recipe)
        {
            launcher.SetStatus("已识别 · 菜谱制作页");
        }
        else
        {
            launcher.SetStatus("烹饪识别已开启 · 等待进入制作页或自由烹饪");
        }
    }

    private async void OnTick(object? sender, EventArgs args)
    {
        if (!GameWindow.IsWindow(target))
        {
            Stop();
            diagnostics.Record("目标窗口已关闭");
            launcher.SetStatus("游戏窗口已关闭 · 刷新并重新选择窗口");
            return;
        }

        nint foreground = GameWindow.GetForegroundWindow();
        if ((foreground != target && (foreground == 0 || foreground != overlay.Handle)) || GameWindow.IsIconic(target))
        {
            diagnostics.State(GameWindow.IsIconic(target) ? "目标窗口已最小化" : "目标窗口不在前台");
            ResetView();
            return;
        }

        var bounds = GameWindow.Bounds(target);
        uint dpi = GameWindow.GetDpiForWindow(target);
        string geometry = $"{bounds.Width}×{bounds.Height}，DPI {dpi}";
        if (bounds.Width < ScreenVision.Reference.Width || bounds.Height < ScreenVision.Reference.Height)
        {
            ResetView();
            diagnostics.State($"窗口尺寸或比例不支持：{geometry}");
            launcher.SetStatus("游戏窗口太小。请放大窗口或切到无边框模式。");
            return;
        }

        try
        {
            using var screen = GameWindow.Capture(bounds);
            using var preview = ScreenVision.Normalize(screen);
            if (ScreenVision.LooksBlank(preview))
            {
                if (cookPages.Observe(CookingPage.Other))
                    ChangePage();
                diagnostics.State($"捕获画面疑似黑屏：{geometry}");
                launcher.SetStatus("捕获画面疑似黑屏。可切换到无边框或窗口化后重试。");
                return;
            }

            Rectangle viewport = ScreenVision.FindViewport(preview, screen.Size);
            using var cropped = viewport.Size == screen.Size ? null : ScreenVision.Normalize(screen, viewport);
            var overlayBounds = new Rectangle(bounds.X + viewport.X, bounds.Y + viewport.Y,
                viewport.Width, viewport.Height);
            bool recovered = diagnostics.State($"捕获成功：{geometry}，有效画面 {viewport.Width}×{viewport.Height}");
            if (recovered && cookPages.ActivePage == CookingPage.Other)
                launcher.SetStatus("烹饪识别已开启 · 等待进入制作页或自由烹饪");
            await UpdateFromFrame(cropped ?? preview, overlayBounds, screen, viewport);
        }
        catch (Exception error) when (error is Win32Exception or System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            if (cookPages.Observe(CookingPage.Other))
                ChangePage();
            diagnostics.State($"捕获或显示失败：{geometry}，{error.GetType().Name} 0x{error.HResult:X8}");
            launcher.SetStatus("无法捕获选定窗口。可切换到无边框或窗口化后重试。");
        }
    }

    private async Task UpdateFromFrame(Bitmap frame, Rectangle bounds, Image fullResolution, Rectangle viewport)
    {
        var page = ScreenVision.Detect(frame, out var clues, out Point offset);
        bool changed = cookPages.Observe(page);
        if (changed)
            ChangePage();
        if (changed || DateTime.UtcNow >= nextVisionLog)
        {
            diagnostics.Record($"画面判定 {page}，稳定页面 {cookPages.ActivePage}，线索（标题条、底板、食材槽、自由页）{clues}，偏移 {offset.X},{offset.Y}");
            nextVisionLog = DateTime.UtcNow.AddSeconds(5);
        }
        if (page == CookingPage.Other || page != cookPages.ActivePage)
            return;

        overlay.Display(bounds);
        diagnostics.State(overlay.IsVisible ? $"问号覆盖层已显示：{page}" : "问号覆盖层无法显示：可用空间不足", "overlay");
        if (page == CookingPage.FreeCooking)
            return;

        byte[] observedTitle = ScreenVision.ReadTitleMask(frame, offset);
        if (recipeTitles.Observe(observedTitle))
        {
            titleReadAttempts = 0;
            currentTitle = "";
            readError = null;
            UpdateCard();
        }

        var activeTitle = recipeTitles.ActiveTitle;
        if (reading || activeTitle is null || ReferenceEquals(lastReadTitle, activeTitle) ||
            !ScreenVision.SimilarTitles(activeTitle, observedTitle) ||
            DateTime.UtcNow - lastReadAt < TimeSpan.FromMilliseconds(700))
            return;

        reading = true;
        lastReadTitle = activeTitle;
        titleReadAttempts++;
        lastReadAt = DateTime.UtcNow;
        try
        {
            string? knownTitle = ScreenVision.MatchKnownTitle(activeTitle);
            string title = knownTitle ?? await reader.ReadAsync(ScreenVision.ReadTitleImage(fullResolution, viewport, offset));
            if (knownTitle is null && book.Find(title) is null && ReferenceEquals(activeTitle, recipeTitles.ActiveTitle))
                title = await RetryTitle(fullResolution, viewport, offset, title);
            if (ReferenceEquals(activeTitle, recipeTitles.ActiveTitle))
            {
                currentTitle = title;
                RecipeMatch result = book.Match(title);
                if (result.Candidates.Length == 0 && !result.IsExact && titleReadAttempts == 1)
                    lastReadTitle = null;
                string outcome = result.IsExact ? "菜名精确匹配"
                    : result.Candidates.Length > 0 ? "菜名有相近候选"
                    : title.Length == 0 ? "菜名未读出" : "菜名无匹配";
                diagnostics.Record(outcome);
                readError = title.Length == 0 ? "未识别到菜名。" : null;
                UpdateCard();
            }
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException or IOException or Win32Exception or FormatException)
        {
            if (ReferenceEquals(activeTitle, recipeTitles.ActiveTitle))
            {
                if (titleReadAttempts == 1 && error is (TimeoutException or IOException or Win32Exception))
                    lastReadTitle = null;
                diagnostics.Record($"菜名读取失败：{error.GetType().Name}");
                readError = error is InvalidOperationException ? error.Message : "读取菜名失败，请查看游戏窗口。";
                UpdateCard();
            }
        }
        finally
        {
            reading = false;
            if (target == 0)
                reader.Dispose();
        }
    }

    private async Task<string> RetryTitle(Image frame, Rectangle viewport, Point offset, string firstReading)
    {
        RecipeMatch first = book.Match(firstReading);
        try
        {
            string secondReading = await reader.ReadAsync(ScreenVision.ReadTitleImage(frame, viewport, offset, softerContrast: true));
            RecipeMatch second = book.Match(secondReading);
            if (second.IsExact || (first.Candidates.Length == 0 && (second.Candidates.Length > 0 || firstReading.Length == 0)))
                return secondReading;
        }
        catch (Exception error) when (firstReading.Length > 0 &&
            error is (InvalidOperationException or TimeoutException or IOException or Win32Exception or FormatException))
        {
            // Keep the first reading if the optional second OCR pass fails.
        }
        return firstReading;
    }

    private void UpdateCard()
    {
        RecipeMatch match = book.Match(currentTitle);
        if (match.IsExact && match.Selected is Recipe exact)
        {
            overlay.UpdateRecipe(exact.Name, exact.Describe());
        }
        else if (match.Candidates.Length > 0)
        {
            overlay.UpdateSuggestions(currentTitle, match);
        }
        else
        {
            string guidance = "\n可在主窗口的「菜谱查询」手动查找。";
            string details = book.Error ?? (currentTitle.Length > 0
                ? "未找到足够相近的菜谱。" + guidance
                : readError is null ? "正在识别菜名…" : readError + guidance);
            overlay.UpdateRecipe(currentTitle.Length > 0 ? currentTitle : "当前菜谱", details);
        }
    }
    private void Exit()
    {
        launcher.SaveWindowSize();
        stopped = true;
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        stopped = true;
        Stop();
        reader.Dispose();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        art.Dispose();
    }
}
