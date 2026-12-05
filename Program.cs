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
        using var frame = ScreenVision.Normalize(original);
        var page = ScreenVision.Detect(frame);
        Console.WriteLine(page);
        if (page != CookingPage.Recipe)
            return 0;

        using var reader = new TitleReader();
        try
        {
            string title = ScreenVision.MatchKnownTitle(ScreenVision.ReadTitleMask(frame))
                ?? reader.ReadAsync(ScreenVision.ReadTitleImage(original)).GetAwaiter().GetResult();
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
    private DateTime lastReadAt;
    private string currentTitle = "";
    private string? readError;

    public Assistant(DesktopSettings settings)
    {
        book.Reload();
        launcher = new LauncherWindow(book, art, Start, Stop, settings);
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
            launcher.SetStatus("游戏窗口已关闭，请刷新后重新选择。");
            return;
        }
        ResetView();
        target = window.Handle;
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
        overlay.Clear();
        recipeTitles.Reset();
        lastReadTitle = null;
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
            launcher.SetStatus("游戏窗口已关闭 · 刷新并重新选择窗口");
            return;
        }

        nint foreground = GameWindow.GetForegroundWindow();
        if ((foreground != target && foreground != overlay.Handle) || GameWindow.IsIconic(target))
        {
            ResetView();
            return;
        }

        var bounds = GameWindow.Bounds(target);
        double aspect = bounds.Height > 0 ? (double)bounds.Width / bounds.Height : 0;
        if (bounds.Width < 900 || bounds.Height < 500 || Math.Abs(aspect - 16.0 / 9.0) > 0.15)
        {
            ResetView();
            launcher.SetStatus("首版使用约 16:9 的窗口化或无边框画面。");
            return;
        }

        try
        {
            using var screen = GameWindow.Capture(bounds);
            using var frame = ScreenVision.Normalize(screen);
            await UpdateFromFrame(frame, bounds, screen);
        }
        catch (Exception error) when (error is Win32Exception or System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            if (cookPages.Observe(CookingPage.Other))
                ChangePage();
            launcher.SetStatus("无法捕获选定窗口。可切换到无边框或窗口化后重试。");
        }
    }

    private async Task UpdateFromFrame(Bitmap frame, Rectangle bounds, Image fullResolution)
    {
        var page = ScreenVision.Detect(frame);
        if (cookPages.Observe(page))
            ChangePage();
        if (page == CookingPage.Other || page != cookPages.ActivePage)
            return;

        overlay.Display(bounds);
        if (page == CookingPage.FreeCooking)
            return;

        byte[] observedTitle = ScreenVision.ReadTitleMask(frame);
        if (recipeTitles.Observe(observedTitle))
        {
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
        lastReadAt = DateTime.UtcNow;
        try
        {
            string? knownTitle = ScreenVision.MatchKnownTitle(activeTitle);
            string title = knownTitle ?? await reader.ReadAsync(ScreenVision.ReadTitleImage(fullResolution));
            if (knownTitle is null && book.Find(title) is null && ReferenceEquals(activeTitle, recipeTitles.ActiveTitle))
                title = await RetryTitle(fullResolution, title);
            if (ReferenceEquals(activeTitle, recipeTitles.ActiveTitle))
            {
                currentTitle = title;
                readError = title.Length == 0 ? "未识别到菜名。" : null;
                UpdateCard();
            }
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException or IOException or Win32Exception or FormatException)
        {
            if (ReferenceEquals(activeTitle, recipeTitles.ActiveTitle))
            {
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

    private async Task<string> RetryTitle(Image frame, string firstReading)
    {
        RecipeMatch first = book.Match(firstReading);
        try
        {
            string secondReading = await reader.ReadAsync(ScreenVision.ReadTitleImage(frame, softerContrast: true));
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




