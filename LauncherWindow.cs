using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using DrawingRectangle = System.Drawing.Rectangle;

namespace Cookbook;

enum CloseChoice { Cancel, Tray, Exit }

sealed partial class LauncherWindow : Window
{
    private readonly ComboBox windows = new() { MaxWidth = 500, MaxDropDownHeight = 240, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock status = Theme.Text("待命 · 选择游戏窗口开始识别", 13, Theme.Muted);
    private readonly DesktopSettings settings;
    private readonly CookingDiagnostics diagnostics;
    private readonly RecipeBook book;
    private readonly RecipeGallery gallery;
    private readonly DispatcherTimer resizeSave;

    public LauncherWindow(RecipeBook book, TrayArt art, Action<WindowChoice> start, Action stop, DesktopSettings settings, CookingDiagnostics diagnostics)
    {
        this.settings = settings;
        this.diagnostics = diagnostics;
        this.book = book;
        Title = "杏鲍菇助手";
        UseLayoutRounding = true;
        Icon = art.Image;
        MinWidth = Math.Min(690, SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(465, SystemParameters.WorkArea.Height);
        Width = Fit(settings.WindowWidth, 950, MinWidth, SystemParameters.WorkArea.Width);
        Height = Fit(settings.WindowHeight, 640, MinHeight, SystemParameters.WorkArea.Height);
        ResizeMode = ResizeMode.CanResize;
        WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = HeaderHeight - ResizeBorder,
            ResizeBorderThickness = new Thickness(ResizeBorder),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Cream;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Resources["Ink"] = Theme.Ink;
        Resources["Sidebar"] = Theme.Sidebar;
        Resources["Surface"] = Theme.Surface;
        Resources["Line"] = Theme.Line;
        Resources["Select"] = Theme.Selection;
        Resources["Cream"] = Theme.Cream;
        ApplyAppearance();
        Activated += (_, _) => { if (settings.Appearance == AppearanceMode.System) ApplyAppearance(); };
        SystemEvents.UserPreferenceChanged += SystemPreferenceChanged;
        resizeSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        resizeSave.Tick += (_, _) => { resizeSave.Stop(); SaveWindowSize(); };
        SizeChanged += (_, _) =>
        {
            if (WindowState != WindowState.Normal || !IsVisible)
                return;
            resizeSave.Stop();
            resizeSave.Start();
        };
        Closed += (_, _) =>
        {
            resizeSave.Stop();
            SystemEvents.UserPreferenceChanged -= SystemPreferenceChanged;
        };

        var layout = new DockPanel { Background = Theme.Cream };
        var banner = CreateHeader(art);
        DockPanel.SetDock(banner, Dock.Top);
        layout.Children.Add(banner);

        var footer = new Border { Padding = new Thickness(20, 10, 20, 10), Background = Theme.Sidebar, Child = status,
            BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);

        var tabs = new TabControl { TabStripPlacement = Dock.Left, Background = Theme.Cream };
        tabs.Template = Parse<ControlTemplate>(TabLayout);
        tabs.ItemContainerStyle = Parse<Style>(TabItemStyle);

        AddTab(tabs, "识别助手", "M2 7 L8 2 L14 7 V14 H10 V9 H6 V14 H2 Z", CreateModules(start, stop, () => tabs.SelectedIndex = 1, () => tabs.SelectedIndex = 2));
        gallery = new RecipeGallery(book, OpenRecipe, SetStatus, () => ShowRecipeEditor(null), ShowRecipeChanges);
        AddTab(tabs, "菜谱查询", "M3 2 H12 V14 H3 Z M6 5 H10 M6 8 H10 M6 11 H9", gallery);
        AddTab(tabs, "友邻喜好", "M8 14 L2 8 C-2 2 5 0 8 5 C11 0 18 2 14 8 Z", CreateNeighbors());
        AddTab(tabs, "使用教学", "M3 2 H12 V14 H3 Z M6 6 Q6 4 8 4 Q10 4 10 6 Q10 7 8 8 V9 M8 11 V11.5", CreateTutorial(() => tabs.SelectedIndex = 0));
        AddTab(tabs, "设置", "M2 4 H14 M2 8 H14 M2 12 H14 M5 2 V6 M10 6 V10 M6 10 V14", CreatePreferences());
        tabs.SelectionChanged += (_, args) =>
        {
            if (args.OriginalSource == tabs && tabs.SelectedItem is TabItem tab)
                diagnostics.Record($"Tab index={tabs.SelectedIndex}");
        };
        layout.Children.Add(tabs);
        Content = layout;
    }

    private static T Parse<T>(string xaml) => (T)XamlReader.Parse(xaml);

    private static double Fit(double value, double fallback, double minimum, double maximum) =>
        Math.Clamp(double.IsFinite(value) ? value : fallback, minimum, Math.Max(minimum, maximum));

    private static StackPanel Panel() => new() { Margin = new Thickness(24, 19, 24, 22), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Stretch };
    private static ScrollViewer Page(UIElement panel) => new() { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private static Border Card(UIElement section) => new()
    {
        Background = Theme.Surface, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
        Padding = new Thickness(17, 15, 17, 15), CornerRadius = new CornerRadius(13),
        Child = section
    };

    private static void AddTab(TabControl tabs, string name, string icon, UIElement view)
    {
        var item = new TabItem { Header = Navigation(name, icon), Content = view };
        System.Windows.Automation.AutomationProperties.SetName(item, name);
        tabs.Items.Add(item);
    }
    private void SystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs args)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (settings.Appearance == AppearanceMode.System)
                ApplyAppearance();
        });
    }

    private void ApplyAppearance() => Theme.Apply(settings.IsDark);

    private const double HeaderHeight = 52;
    private const double ResizeBorder = 6;

    private Border CreateHeader(TrayArt art)
    {
        var row = new DockPanel { LastChildFill = true };
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0)
        };
        controls.Children.Add(WindowButton("最小化", "M 2 10 H 12", () => SystemCommands.MinimizeWindow(this)));
        var maximize = WindowButton("最大化", "M 2 2 H 12 V 12 H 2 Z", () =>
        {
            if (WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(this);
            else
                SystemCommands.MaximizeWindow(this);
        });
        controls.Children.Add(maximize);
        controls.Children.Add(WindowButton("关闭", "M 2 2 L 12 12 M 12 2 L 2 12", Close, isClose: true));
        StateChanged += (_, _) =>
        {
            bool maximized = WindowState == WindowState.Maximized;
            SetWindowButtonLabel(maximize, maximized ? "还原" : "最大化");
            ((System.Windows.Shapes.Path)maximize.Content).Data = Geometry.Parse(maximized
                ? "M 4 4 V 2 H 12 V 10 H 10 M 2 4 H 10 V 12 H 2 Z"
                : "M 2 2 H 12 V 12 H 2 Z");
        };
        DockPanel.SetDock(controls, Dock.Right);
        row.Children.Add(controls);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        titleRow.Children.Add(new Image { Source = art.Image, Width = 30, Height = 30, Margin = new Thickness(0, 0, 9, 0) });
        var title = Theme.Text("杏鲍菇助手", 16, Theme.Ink, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        titleRow.Children.Add(title);
        row.Children.Add(titleRow);
        return new Border { Height = HeaderHeight, Background = Theme.Sidebar, Child = row };
    }

    private static Button WindowButton(string label, string icon, Action action, bool isClose = false)
    {
        var button = Theme.Button(label, (_, _) => action(), Brushes.Transparent);
        button.Width = 38;
        button.Height = 31;
        button.Padding = new Thickness(0);
        button.Content = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(icon), Stroke = Theme.Ink, StrokeThickness = 1.25,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
        var hover = Theme.Brush(isClose ? "#E69494" : "#A3CFC2");
        button.MouseEnter += (_, _) => { button.Background = hover; button.Opacity = 1; };
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        SetWindowButtonLabel(button, label);
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        return button;
    }

    private static void SetWindowButtonLabel(Button button, string label)
    {
        button.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(button, label);
    }
    private void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { diagnostics.Record($"Settings save failed {CookingDiagnostics.ErrorCode(error)}"); SetStatus("无法保存设置，本次改动仍然生效。"); }
    }

    public void SaveWindowSize()
    {
        var bounds = RestoreBounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
            return;
        if (Math.Abs(bounds.Width - settings.WindowWidth) < 1 && Math.Abs(bounds.Height - settings.WindowHeight) < 1)
            return;
        settings.WindowWidth = bounds.Width;
        settings.WindowHeight = bounds.Height;
        SaveSettings();
    }

    public CloseChoice AskClose()
    {
        var dialog = new Window
        {
            Owner = this, Title = "关闭杏鲍菇助手", Width = 425, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Background = Theme.Cream, FontFamily = FontFamily, Icon = Icon
        };
        var result = CloseChoice.Cancel;
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(Theme.Text("关闭主窗口", 21, bold: true));
        panel.Children.Add(Theme.Text("收起后仍可从系统托盘打开。彻底退出会停止识别。", 14, Theme.Muted));
        var buttons = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        var tray = Theme.Button("收起到托盘", (_, _) => { result = CloseChoice.Tray; dialog.DialogResult = true; });
        tray.Margin = new Thickness(0, 0, 8, 4);
        tray.IsDefault = true;
        buttons.Children.Add(tray);
        var exit = Theme.Button("彻底退出", (_, _) => { result = CloseChoice.Exit; dialog.DialogResult = true; }, Theme.Secondary);
        exit.Margin = new Thickness(0, 0, 8, 4);
        buttons.Children.Add(exit);
        var cancel = Theme.Button("取消", (_, _) => dialog.DialogResult = false, Theme.Secondary);
        cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        dialog.ShowDialog();
        return result;
    }

    public void RefreshWindows()
    {
        var previous = (windows.SelectedItem as WindowChoice)?.Handle;
        var choices = GameWindow.List().Prepend(new WindowChoice(0, "不选择窗口")).ToArray();
        diagnostics.Record($"Window refresh, available={choices.Length - 1} gameTitleFound={choices.Any(c => GameWindow.IsGameTitle(c.Title))}");
        windows.ItemsSource = choices;
        windows.SelectedItem = choices.FirstOrDefault(choice => choice.Handle == previous)
            ?? choices.FirstOrDefault(choice => GameWindow.IsGameTitle(choice.Title))
            ?? choices[0];
    }

    public void SetStatus(string text) => status.Text = text;

}
