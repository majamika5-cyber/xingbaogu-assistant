using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Cookbook;

sealed partial class LauncherWindow
{
    private static Grid Navigation(string title, string icon)
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        var line = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(icon), Stroke = Theme.Muted, StrokeThickness = 1.35,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            VerticalAlignment = VerticalAlignment.Center
        };
        var label = Theme.Text(title, 14);
        label.ClearValue(TextBlock.FontWeightProperty);
        Grid.SetColumn(label, 1);
        header.Children.Add(line);
        header.Children.Add(label);
        return header;
    }

    private UIElement CreateModules(Action<WindowChoice> start, Action stop, Action openGallery)
    {
        var page = Panel();
        page.Children.Add(CookbookArt.Banner("烹饪助手", "进入制作页后，点游戏画面里的「？」查看配方。", 165));

        var row = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });

        var capture = new StackPanel();
        capture.Children.Add(Theme.Text("游戏窗口", 18, bold: true));
        windows.Margin = new Thickness(0, 12, 0, 0);
        windows.Padding = new Thickness(10, 6, 10, 6);
        windows.Foreground = Theme.Ink;
        windows.Template = Parse<ControlTemplate>(ComboLayout);
        windows.ItemContainerStyle = Parse<Style>(ComboItemStyle);
        capture.Children.Add(windows);

        var actions = new WrapPanel { Margin = new Thickness(0, 13, 0, 0) };
        var startButton = Theme.Button("开始烹饪识别", (_, _) =>
        {
            if (windows.SelectedItem is WindowChoice selected && selected.Handle != 0)
                start(selected);
            else
                SetStatus("请选择游戏窗口。若列表里找不到游戏，请启动游戏后刷新。");
        });
        startButton.Margin = new Thickness(0, 0, 7, 6);
        actions.Children.Add(startButton);
        var refresh = Theme.Button("刷新", (_, _) => RefreshWindows(), Theme.Secondary);
        refresh.Margin = new Thickness(0, 0, 7, 6);
        actions.Children.Add(refresh);
        var pause = Theme.Button("停止识别", (_, _) => stop(), Theme.Secondary);
        pause.Margin = new Thickness(0, 0, 0, 6);
        actions.Children.Add(pause);
        capture.Children.Add(actions);
        row.Children.Add(Card(capture));

        var recipes = new StackPanel();
        recipes.Children.Add(new Border { Background = CookbookArt.RecipeShortcut(), CornerRadius = new CornerRadius(10), Height = 67 });
        var heading = Theme.Text("菜谱查询", 17, bold: true);
        heading.Margin = new Thickness(0, 9, 0, 0);
        recipes.Children.Add(heading);
        var browse = Theme.Button("打开菜谱", (_, _) => openGallery(), Theme.Secondary);
        browse.Margin = new Thickness(0, 8, 0, 0);
        browse.HorizontalAlignment = HorizontalAlignment.Left;
        recipes.Children.Add(browse);
        var library = Card(recipes);
        library.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(library, 1);
        row.Children.Add(library);
        page.Children.Add(row);
        return Page(page);
    }

    private static UIElement CreateTutorial(Action openModules)
    {
        var page = Panel();
        page.Children.Add(Theme.Text("使用教学", 29, bold: true));
        var steps = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        steps.Children.Add(TutorialStep("1", "选中游戏窗口",
            "先启动《星布谷地》。在「烹饪助手」选择游戏窗口，点击「开始烹饪识别」。助手会最小化到任务栏。", "主食"));
        steps.Children.Add(TutorialStep("2", "在游戏里点「？」",
            "进入一道菜的制作页，点「？」查看这道菜的配方。进入自由烹饪时，点「？」可以浏览自由烹饪菜单。", "汤羹"));
        steps.Children.Add(TutorialStep("3", "返回或停止",
            "点任务栏上的助手图标可以回到主窗口。在「烹饪助手」或托盘菜单里可以停止识别。", "饮品"));
        page.Children.Add(steps);
        var tip = Theme.Text("看不到「？」时，先确认游戏在前台。可以切换到无边框或窗口化，再从「设置」导出日志。", 13, Theme.Muted);
        tip.Margin = new Thickness(0, 4, 0, 12);
        page.Children.Add(tip);
        var open = Theme.Button("前往烹饪助手", (_, _) => openModules());
        open.HorizontalAlignment = HorizontalAlignment.Left;
        page.Children.Add(open);
        return Page(page);
    }

    private static Border TutorialStep(string number, string heading, string description, string category)
    {
        var row = new DockPanel { Margin = new Thickness(14, 12, 14, 12) };
        var badge = new Border
        {
            Background = Theme.Surface, Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 11, 0),
            Child = new TextBlock
            {
                Text = number, Foreground = Theme.Ink, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);
        var words = new StackPanel();
        words.Children.Add(Theme.Text(heading, 16, bold: true));
        var instructions = Theme.Text(description, 13, Theme.Muted);
        instructions.Margin = new Thickness(0, 4, 0, 0);
        words.Children.Add(instructions);
        row.Children.Add(words);
        return new Border
        {
            Background = Theme.CategoryFill(category), BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 9), Child = row
        };
    }

    private UIElement CreatePreferences()
    {
        var page = Panel();
        page.Children.Add(Theme.Text("设置", 29, bold: true));
        var style = new StackPanel();
        style.Children.Add(Theme.Text("界面风格", 18, bold: true));
        var previews = new UniformGrid { Columns = 3, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var option in new[] { ("亮色", AppearanceMode.Light), ("暗色", AppearanceMode.Dark), ("跟随系统", AppearanceMode.System) })
            previews.Children.Add(ThemeChoice(option.Item1, option.Item2));
        style.Children.Add(previews);
        var card = Card(style);
        card.Margin = new Thickness(0, 14, 0, 0);
        page.Children.Add(card);
        page.Children.Add(CreateVersionCard());
        var catalog = new DockPanel();
        var updateCatalog = Theme.Button("更新菜谱", async (sender, _) =>
        {
            var button = (Button)sender;
            button.IsEnabled = false;
            button.Content = "检查中…";
            try
            {
                string result = await book.UpdateCatalogAsync();
                gallery.RefreshRecipes();
                SetStatus(result);
            }
            finally
            {
                button.Content = "更新菜谱";
                button.IsEnabled = true;
            }
        }, Theme.Secondary);
        DockPanel.SetDock(updateCatalog, Dock.Right);
        catalog.Children.Add(updateCatalog);
        var details = new StackPanel();
        details.Children.Add(Theme.Text("菜谱库", 16, bold: true));
        details.Children.Add(Theme.Text("从 GitHub 获取内置配方，优先使用你编辑的菜谱。", 13, Theme.Muted));
        catalog.Children.Add(details);
        var catalogCard = Card(catalog);
        catalogCard.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(catalogCard);
        page.Children.Add(CreateDiagnosticsCard());
        return Page(page);
    }

    private static readonly string UpdatePageUrl = "https://github.com/majamika5-cyber/xingbaogu-assistant/releases";

    private Border CreateVersionCard()
    {
        var content = new DockPanel();
        string label = CookingDiagnostics.VersionLabel;
        var pageAvailable = Uri.TryCreate(UpdatePageUrl, UriKind.Absolute, out var updatePage) && updatePage.Scheme == Uri.UriSchemeHttps;

        var update = Theme.Button("检查更新", (_, _) =>
        {
            if (updatePage is null || !pageAvailable)
                return;
            try
            {
                Process.Start(new ProcessStartInfo(updatePage.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                SetStatus("无法打开更新页面。");
            }
        }, Theme.Secondary);
        update.IsEnabled = pageAvailable;
        update.Opacity = pageAvailable ? 1 : 0.55;
        update.VerticalAlignment = VerticalAlignment.Center;
        update.Margin = new Thickness(12, 0, 0, 0);
        if (!pageAvailable)
        {
            update.ToolTip = "更新页面地址尚未配置";
            ToolTipService.SetShowOnDisabled(update, true);
        }
        DockPanel.SetDock(update, Dock.Right);
        content.Children.Add(update);

        var description = new StackPanel();
        description.Children.Add(Theme.Text("版本", 16, bold: true));
        var number = Theme.Text(label, 13, Theme.Muted);
        number.Margin = new Thickness(0, 4, 0, 0);
        description.Children.Add(number);
        content.Children.Add(description);
        var card = Card(content);
        card.Margin = new Thickness(0, 12, 0, 0);
        return card;
    }

    private Border CreateDiagnosticsCard()
    {
        var content = new StackPanel();
        content.Children.Add(Theme.Text("故障诊断", 16, bold: true));
        var description = Theme.Text("复现后导出本次运行的日志。提交会打开 GitHub 草稿，发布后可公开查看。", 13, Theme.Muted);
        description.Margin = new Thickness(0, 4, 0, 10);
        content.Children.Add(description);
        var actions = new WrapPanel();
        var export = Theme.Button("导出日志", (_, _) => ExportDiagnostics(), Theme.Secondary);
        export.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(export);
        actions.Children.Add(Theme.Button("提交错误日志", (_, _) => OpenIssueDraft(), Theme.Secondary));
        content.Children.Add(actions);
        var card = Card(content);
        card.Margin = new Thickness(0, 12, 0, 0);
        return card;
    }

    private void ExportDiagnostics()
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出识别日志",
            FileName = $"杏鲍菇助手-诊断-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
            Filter = "文本文件 (*.txt)|*.txt"
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            File.WriteAllText(dialog.FileName, diagnostics.Report(), System.Text.Encoding.UTF8);
            SetStatus("诊断日志已导出。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetStatus("无法保存日志，请选择可写入的位置。");
        }
    }

    private void OpenIssueDraft()
    {
        try
        {
            Process.Start(new ProcessStartInfo(diagnostics.IssueDraft().AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            SetStatus("无法打开 GitHub，请导出日志后发送给维护者。");
        }
    }

    private RadioButton ThemeChoice(string label, AppearanceMode mode)
    {
        var preview = new StackPanel { Margin = new Thickness(8) };
        var sample = new Grid { ClipToBounds = true, Height = 69 };
        if (mode == AppearanceMode.System)
        {
            sample.ColumnDefinitions.Add(new ColumnDefinition());
            sample.ColumnDefinitions.Add(new ColumnDefinition());
            sample.Children.Add(ThemeSample(false));
            var darkHalf = ThemeSample(true);
            Grid.SetColumn(darkHalf, 1);
            sample.Children.Add(darkHalf);
        }
        else
            sample.Children.Add(ThemeSample(mode == AppearanceMode.Dark));
        preview.Children.Add(new Border { CornerRadius = new CornerRadius(8), Child = sample });
        var caption = Theme.Text(label, 13, bold: true);
        caption.Margin = new Thickness(0, 8, 0, 2);
        preview.Children.Add(caption);
        var item = new RadioButton
        {
            Content = preview, GroupName = "Appearance", IsChecked = settings.Appearance == mode,
            Foreground = Theme.Ink, Background = Theme.Cream, BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 4), Cursor = Cursors.Hand
        };
        AutomationProperties.SetName(item, label);
        var outline = new FrameworkElementFactory(typeof(Border));
        outline.Name = "Preview";
        outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        outline.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        outline.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        outline.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        outline.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = outline };
        var selected = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush("#54A991"), "Preview"));
        selected.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Preview"));
        template.Triggers.Add(selected);
        item.Template = template;
        item.Checked += (_, _) => { settings.Appearance = mode; ApplyAppearance(); SaveSettings(); };
        return item;
    }

    private static DockPanel ThemeSample(bool dark)
    {
        var demo = new DockPanel { Background = Theme.Brush(dark ? "#263A45" : "#F3EFE1") };
        var top = new Border { Background = Theme.Brush("#22383F"), Height = 12 };
        DockPanel.SetDock(top, Dock.Top);
        demo.Children.Add(top);
        var rail = new Border { Width = 17, Background = Theme.Brush(dark ? "#314B53" : "#CFDDCE") };
        DockPanel.SetDock(rail, Dock.Left);
        demo.Children.Add(rail);
        var card = new Border
        {
            Margin = new Thickness(6), CornerRadius = new CornerRadius(4),
            Background = Theme.Brush(dark ? "#42645B" : "#BEDCC9")
        };
        demo.Children.Add(card);
        return demo;
    }

    internal static void StyleRecipePicker(ComboBox picker)
    {
        picker.Foreground = Theme.Ink;
        picker.Template = Parse<ControlTemplate>(ComboLayout);
        picker.ItemContainerStyle = Parse<Style>(ComboItemStyle);
    }

    private void ShowRecipeEditor(Recipe? recipe)
    {
        var editor = new RecipeEditor(this, book, recipe);
        if (editor.ShowDialog() == true)
        {
            gallery.RefreshRecipes();
            SetStatus(recipe is null ? "已添加玩家菜谱" : "已保存菜谱修改");
        }
    }

    private void ShowRecipeChanges()
    {
        var manager = new RecipeChangeManager(this, book);
        manager.ShowDialog();
        if (manager.Changed)
        {
            gallery.RefreshRecipes();
            SetStatus("玩家菜谱已更新");
        }
    }

    private void OpenRecipe(Recipe recipe)
    {
        var dialog = new Window
        {
            Owner = this, Title = recipe.Name, Width = Math.Min(490, ActualWidth - 25), SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height * 0.82, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Background = Theme.Surface, FontFamily = FontFamily
        };
        var form = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(20, 16, 20, 15) };
        var close = Theme.Button("关闭", (_, _) => dialog.Close(), Theme.Secondary);
        close.IsCancel = true;
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = new Thickness(10, 1, 0, 0);
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        bool editRequested = false;
        var edit = Theme.Button("编辑", (_, _) => { editRequested = true; dialog.Close(); });
        edit.VerticalAlignment = VerticalAlignment.Top;
        edit.Margin = new Thickness(8, 1, 0, 0);
        DockPanel.SetDock(edit, Dock.Right);
        header.Children.Add(edit);
        var labels = new StackPanel();
        labels.Children.Add(Theme.Text(recipe.Name, 25, bold: true));
        var info = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        var metaText = string.Join(" · ", new[] { recipe.Cookware, recipe.Category, recipe.Mode == "自由烹饪" ? recipe.Mode : null }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        var meta = Theme.Text(metaText, 13, Theme.Muted);
        meta.VerticalAlignment = VerticalAlignment.Center;
        meta.Margin = new Thickness(0, 0, 9, 0);
        info.Children.Add(meta);
        info.Children.Add(RecipeGallery.QualityPill(recipe.Quality));
        labels.Children.Add(info);
        header.Children.Add(labels);
        var hero = new Border { Background = Theme.CategoryFill(recipe.Category), Child = header };
        DockPanel.SetDock(hero, Dock.Top);
        form.Children.Add(hero);
        var detail = new StackPanel { Margin = new Thickness(20, 15, 20, 21) };
        if (recipe.Ingredients is { Length: > 0 })
        {
            detail.Children.Add(Theme.Text("食材", 15, bold: true));
            foreach (var ingredient in recipe.Ingredients)
            {
                var line = new DockPanel();
                var amount = Theme.Text(ingredient.Amount, 14, Theme.Muted, bold: true);
                amount.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(amount, Dock.Right);
                line.Children.Add(amount);
                string name = string.IsNullOrEmpty(ingredient.Requirement) ? ingredient.Name : ingredient.Name + " · " + ingredient.Requirement;
                line.Children.Add(Theme.Text(name, 14, bold: true));
                detail.Children.Add(new Border
                {
                    Background = Theme.Cream, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 5, 0, 0), Child = line
                });
            }
        }
        else if (recipe.Category is not ("奇迹盛宴" or "神秘菜肴"))
            detail.Children.Add(Theme.Text("食材配方尚未录入。", 14, Theme.Muted));

        if (!string.IsNullOrWhiteSpace(recipe.Note))
        {
            var note = Theme.Text(recipe.Note, 13, Theme.Muted);
            note.Margin = new Thickness(0, 12, 0, 0);
            detail.Children.Add(note);
        }
        form.Children.Add(new ScrollViewer { Content = detail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Child = form };
        dialog.ShowDialog();
        if (editRequested)
            ShowRecipeEditor(recipe);
    }
}
