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

        using var log = new CookingDiagnostics();
        log.Begin(Path.Combine(AppContext.BaseDirectory, "Diagnostics"));
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) log.Crash(ex); };
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.DispatcherUnhandledException += (_, e) => log.Crash(e.Exception);
        var settings = DesktopSettings.Load();
        using var assistant = new Assistant(settings, log);
        assistant.ShowLauncher();
        var pulse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        pulse.Tick += (_, _) => log.Pulse();
        log.Pulse();
        pulse.Start();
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
    private readonly CookingDiagnostics diagnostics;
    private DateTime nextVisionLog;
    private readonly TrayArt art = new();
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ToolStripMenuItem stopAction;
    private readonly LauncherWindow launcher;
    private readonly OrderHints orders = new();
    private readonly RecipeOverlay overlay = new();
    private readonly TitleReader reader = new();
    private readonly DispatcherTimer timer;
    private nint target;
    private readonly CookingPageTracker cookPages = new();
    private readonly RecipeTitleTracker recipeTitles = new();
    private bool reading;
    private int conversation;
    private DateTime nextNameCheck;
    private Neighbor? speaker;
    private bool choseSpeaker;
    private int missedNames;
    private bool stopped;
    private byte[]? lastReadTitle;
    private int titleReadAttempts;
    private DateTime lastReadAt;
    private string currentTitle = "";
    private string? readError;

    public Assistant(DesktopSettings settings, CookingDiagnostics log)
    {
        diagnostics = log;
        overlay.Log = log;
        book.Log = log;
        book.Reload();
        diagnostics.Record($"recipes={book.Entries.Length} edits={book.Changes.Length} loadError={book.Error != null} neighbors={Neighbor.All.Length} monitors={Forms.Screen.AllScreens.Length} theme={settings.Appearance}");
        launcher = new LauncherWindow(book, art, Start, Stop, settings, diagnostics);
        diagnostics.Record("App ready");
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
            diagnostics.Record("Start failed: window closed");
            launcher.SetStatus("游戏窗口已关闭，请刷新后重新选择。");
            return;
        }
        ResetView();
        target = window.Handle;
        nextVisionLog = DateTime.MinValue;
        diagnostics.Record($"selectedGameTitle={GameWindow.IsGameTitle(window.Title)}");
        diagnostics.Count("Starts");
        diagnostics.State("Recognition started");
        stopAction.Enabled = true;
        tray.Text = "杏鲍菇助手 · 画面识别";
        book.Reload();
        launcher.SaveWindowSize();
        launcher.WindowState = WindowState.Minimized;
        GameWindow.SetForegroundWindow(target);
        launcher.SetStatus("画面识别已开启 · 切回游戏后开始");
        timer.Start();
    }

    private void Stop()
    {
        diagnostics.State("Recognition stopped");
        timer.Stop();
        target = 0;
        ResetView();
        if (!reading)
            reader.Dispose();
        stopAction.Enabled = false;
        tray.Text = "杏鲍菇助手 · 待命";
        launcher.SetStatus("待命 · 选择游戏窗口开始识别");
    }

    private void ResetView()
    {
        cookPages.Reset();
        ChangePage();
    }

    private void ChangePage()
    {
        if (overlay.IsVisible)
            diagnostics.State("Overlay hidden", "overlay");
        if (cookPages.ActivePage != CookingPage.Other) diagnostics.Count("StablePages");
        if (speaker != null || missedNames > 0) diagnostics.State("Dialogue ended", "neighbor");
        orders.Clear();
        conversation++;
        nextNameCheck = DateTime.MinValue;
        speaker = null;
        choseSpeaker = false;
        missedNames = 0;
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
        else if (cookPages.ActivePage == CookingPage.Dialogue)
        {
            launcher.SetStatus("已识别 · 友邻对话");
            overlay.UpdateNeighbor(null, ChooseSpeaker);
        }
        else if (cookPages.ActivePage == CookingPage.Recipe)
        {
            launcher.SetStatus("已识别 · 菜谱制作页");
        }
        else
        {
            launcher.SetStatus("等待进入烹饪页、星订单或友邻对话");
        }
    }

    private async void OnTick(object? sender, EventArgs args)
    {
        if (!GameWindow.IsWindow(target))
        {
            Stop();
            diagnostics.Record("Target closed");
            launcher.SetStatus("游戏窗口已关闭 · 刷新并重新选择窗口");
            return;
        }

        nint foreground = GameWindow.GetForegroundWindow();
        if ((foreground != target && (foreground == 0 || foreground != overlay.Handle && !orders.Owns(foreground))) || GameWindow.IsIconic(target))
        {
            diagnostics.State(GameWindow.IsIconic(target) ? "Target minimized" : "Target in background");
            ResetView();
            return;
        }

        var bounds = GameWindow.Bounds(target);
        uint dpi = GameWindow.GetDpiForWindow(target);
        string geometry = $"{bounds.Width}×{bounds.Height}，DPI {dpi}";
        if (bounds.Width < ScreenVision.Reference.Width || bounds.Height < ScreenVision.Reference.Height)
        {
            ResetView();
            diagnostics.State($"Unsupported window geometry:{geometry}");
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
                orders.Clear();
                diagnostics.Count("BlankFrames");
                diagnostics.State($"Possible blank capture:{geometry}");
                launcher.SetStatus("捕获画面疑似黑屏。可切换到无边框或窗口化后重试。");
                return;
            }

            Rectangle viewport = ScreenVision.FindViewport(preview, screen.Size);
            using var cropped = viewport.Size == screen.Size ? null : ScreenVision.Normalize(screen, viewport);
            var overlayBounds = new Rectangle(bounds.X + viewport.X, bounds.Y + viewport.Y,
                viewport.Width, viewport.Height);
            diagnostics.Count("Frames");
            bool recovered = diagnostics.State($"Capture OK:{geometry}, viewport {viewport.Width}×{viewport.Height}");
            if (recovered && cookPages.ActivePage == CookingPage.Other)
                launcher.SetStatus("等待进入烹饪页、星订单或友邻对话");
            await UpdateFromFrame(cropped ?? preview, overlayBounds, screen, viewport);
        }
        catch (Exception error) when (error is Win32Exception or System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            if (cookPages.Observe(CookingPage.Other))
                ChangePage();
            orders.Clear();
            diagnostics.Count("CaptureOrOverlayErrors");
            diagnostics.State($"Capture or overlay failed:{geometry}, {CookingDiagnostics.ErrorCode(error)}");
            launcher.SetStatus("无法捕获选定窗口。可切换到无边框或窗口化后重试。");
        }
    }

    private async Task UpdateFromFrame(Bitmap frame, Rectangle bounds, Image fullResolution, Rectangle viewport)
    {
        var page = ScreenVision.Detect(frame, out var clues, out Point offset);
        var slots = OrderSlot.Locate(frame,viewport.Size);
        if (slots.Count>0 || orders.Active)
            orders.Observe(slots,frame,bounds,book,diagnostics);
        var dialogue = DialogueBox.Locate(frame, out var evidence);
        if (dialogue.HasValue)
            page = CookingPage.Dialogue;
        if (orders.Active) page=CookingPage.StarOrders;
        diagnostics.Count(page.ToString());
        bool changed = cookPages.Observe(page);
        if (changed)
        {
            ChangePage();
            if (page==CookingPage.StarOrders)
            {
                orders.Observe(slots,frame,bounds,book,diagnostics);
                launcher.SetStatus("已识别 · 星订单");
            }
        }
        if (changed || DateTime.UtcNow >= nextVisionLog)
        {
            diagnostics.Record($"Detected {page}, stable {cookPages.ActivePage}, scores(ribbon,panel,slots,free){clues}, offset {offset.X},{offset.Y}, dialogue {evidence}, order titles={slots.Count} visible={orders.Visible}");
            nextVisionLog = DateTime.UtcNow.AddSeconds(5);
        }
        if (page == CookingPage.Other || page != cookPages.ActivePage)
            return;

        if (page==CookingPage.StarOrders)
        {
            if (reading) return;
            reading=true;
            try { await orders.Read((Bitmap)fullResolution,viewport,book,reader,diagnostics); }
            catch(Exception e) when(e is InvalidOperationException or TimeoutException or IOException or Win32Exception or FormatException)
            {
                diagnostics.Count("OcrErrors");
                diagnostics.State($"Order OCR failed: {CookingDiagnostics.ErrorCode(e)}","orders");
            }
            finally { reading=false; if(target==0) reader.Dispose(); }
            return;
        }

        if (page == CookingPage.Dialogue && dialogue is DialogueBox box)
        {
            overlay.Display(bounds, box);
            LogOverlay(page);
            await ReadSpeaker(box, (Bitmap)fullResolution, viewport);
            return;
        }

        overlay.Display(bounds);
        LogOverlay(page);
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
        var watch = System.Diagnostics.Stopwatch.StartNew();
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
                string outcome = result.IsExact ? "ExactRecipe"
                    : result.Candidates.Length > 0 ? "SimilarRecipes"
                    : title.Length == 0 ? "EmptyTitle" : "NoMatch";
                diagnostics.Count(outcome);
                diagnostics.Record($"{outcome} source={(knownTitle is null ? "OCR" : "template")} chars={title.Length} candidates={result.Candidates.Length} index={Array.IndexOf(book.Entries, result.Selected)} attempt={titleReadAttempts} elapsed={watch.ElapsedMilliseconds}ms");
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
                diagnostics.Count("OcrErrors");
                diagnostics.Record($"Recipe OCR failed:{CookingDiagnostics.ErrorCode(error)}");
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

    private void LogOverlay(CookingPage page)
    {
        if (diagnostics.State(overlay.IsVisible ? $"Overlay requested {page}" : "Overlay unavailable: insufficient space", "overlay") && overlay.IsVisible)
            diagnostics.Count("OverlayRequests");
    }

    private void ChooseSpeaker(Neighbor person)
    {
        diagnostics.Record($"Manual neighbor {Array.IndexOf(Neighbor.All, speaker)} -> {Array.IndexOf(Neighbor.All, person)}");
        choseSpeaker = true;
        speaker = person;
        overlay.UpdateNeighbor(person, ChooseSpeaker);
    }

    private async Task ReadSpeaker(DialogueBox box, Bitmap screen, Rectangle viewport)
    {
        if (reading || choseSpeaker || DateTime.UtcNow < nextNameCheck)
            return;
        int active = conversation;
        reading = true;
        nextNameCheck = DateTime.UtcNow.AddSeconds(1);
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            string text = await reader.ReadAsync(box.NameImage(screen, viewport));
            var found = Neighbor.Identify(text);
            bool retry = found is null;
            if (active != conversation || choseSpeaker)
                return;
            if (found is null)
            {
                int shift = missedNames % 2 == 0 ? 1 : -1;
                text = await reader.ReadAsync(box.NameImage(screen, viewport, shift));
                found = Neighbor.Identify(text);
                if (active != conversation || choseSpeaker)
                    return;
            }
            diagnostics.Count(found is null ? "NeighborMiss" : "NeighborMatch");
            if (diagnostics.State($"NeighborIndex={Array.IndexOf(Neighbor.All, found)} chars={text.Length} retry={retry}", "neighbor"))
                diagnostics.Record($"label={box.Label} elapsed={watch.ElapsedMilliseconds}ms");
            if (found is null && ++missedNames < 2)
                return;
            if (found is not null)
                missedNames = 0;

            if (speaker == found)
                return;
            speaker = found;
            overlay.UpdateNeighbor(found, ChooseSpeaker);
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException or IOException or Win32Exception or FormatException)
        {
            if (active != conversation || choseSpeaker)
                return;
            diagnostics.Count("OcrErrors");
            diagnostics.State($"Neighbor OCR failed:{CookingDiagnostics.ErrorCode(error)}", "neighbor");
            nextNameCheck = DateTime.UtcNow.AddSeconds(8);
            speaker = null;
            overlay.UpdateNeighbor(null, ChooseSpeaker);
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
