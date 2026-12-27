using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cookbook;

static class CookbookArt
{
    private static readonly BitmapSource? hero = Load("星球厨房横幅.png");
    private static readonly BitmapSource? shortcut = Load("星球食谱入口.png");

    private static BitmapSource? Load(string asset)
    {
        var assembly = typeof(CookbookArt).Assembly;
        using var stream = assembly.GetManifestResourceStream("Cookbook.Assets." + asset);
        if (stream is null)
            return null;
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var image = decoder.Frames[0];
        image.Freeze();
        return image;
    }

    public static Brush RecipeShortcut() => shortcut is null
        ? Theme.CategoryFill("主食")
        : new ImageBrush(shortcut) { Stretch = Stretch.UniformToFill };

    public static Border Banner(string heading, string description, double height)
    {
        var text = new StackPanel { Margin = new Thickness(22, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Theme.Text(heading, 29, Brushes.White, bold: true));
        var subtitle = Theme.Text(description, 13, Theme.Brush("#EEF1FF"));
        subtitle.MaxWidth = 245;
        subtitle.HorizontalAlignment = HorizontalAlignment.Left;
        subtitle.Margin = new Thickness(0, 5, 0, 0);
        text.Children.Add(subtitle);
        var layers = new Grid();
        layers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        layers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var tone = Color.FromRgb(56, 80, 169);
        if (hero is not null)
        {
            var artwork = new Border
            {
                Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right },
                CornerRadius = new CornerRadius(0, 16, 16, 0)
            };
            Grid.SetColumn(artwork, 1);
            layers.Children.Add(artwork);
            var blend = new Border
            {
                Background = new LinearGradientBrush(
                    [new GradientStop(tone, 0), new GradientStop(Color.FromArgb(0, tone.R, tone.G, tone.B), 0.33)], 0)
            };
            Grid.SetColumn(blend, 1);
            layers.Children.Add(blend);
        }
        Grid.SetColumnSpan(text, 2);
        layers.Children.Add(text);
        var background = new LinearGradientBrush([new GradientStop(Color.FromRgb(42, 56, 127), 0),
            new GradientStop(tone, 0.40), new GradientStop(Color.FromRgb(82, 113, 218), 1)], 0);
        return new Border { Height = height, Background = background, CornerRadius = new CornerRadius(16), Child = layers };
    }
}

sealed class RecipeGallery : DockPanel
{
    private const int PageSize = 24;
    private readonly RecipeBook book;
    private readonly Action<Recipe> openRecipe;
    private readonly TextBox query;
    private readonly TextBlock resultCount = Theme.Text("", 13, Theme.Muted, bold: true);
    private readonly UniformGrid cards = new() { Columns = 3, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ScrollViewer scroller;
    private readonly StackPanel results = new();
    private readonly Button more;
    private Recipe[] matches = [];
    private int shown;
    private string filter = "全部";

    public RecipeGallery(RecipeBook book, Action<Recipe> openRecipe, Action<string> status,
        Action createRecipe, Action manageChanges)
    {
        this.book = book;
        this.openRecipe = openRecipe;
        Margin = new Thickness(24, 19, 24, 0);

        var toolbar = new StackPanel();
        toolbar.Children.Add(CookbookArt.Banner("菜谱查询", "按菜名、食材或品质查找配方。", 120));

        var search = new DockPanel { Margin = new Thickness(0, 15, 0, 11) };
        var reload = Theme.Button("重新载入", (_, _) =>
        {
            book.Reload();
            ApplyFilter();
            status(book.Error ?? $"已载入 {book.Entries.Length} 道菜");
        }, Theme.Secondary);
        reload.Margin = new Thickness(9, 0, 0, 0);
        SetDock(reload, Dock.Right);
        search.Children.Add(reload);
        var manage = Theme.Button("管理修改", (_, _) => manageChanges(), Theme.Secondary);
        manage.Margin = new Thickness(7, 0, 0, 0);
        SetDock(manage, Dock.Right);
        search.Children.Add(manage);
        var add = Theme.Button("新增菜谱", (_, _) => createRecipe());
        add.Margin = new Thickness(7, 0, 0, 0);
        SetDock(add, Dock.Right);
        search.Children.Add(add);

        var searchField = new Grid();
        var searchIcon = Theme.Text("⌕", 21, Theme.Muted);
        searchIcon.Margin = new Thickness(11, -2, 0, 0);
        searchIcon.VerticalAlignment = VerticalAlignment.Center;
        searchIcon.IsHitTestVisible = false;
        query = new TextBox
        {
            Background = Brushes.Transparent, Foreground = Theme.Ink, CaretBrush = Theme.Ink, BorderThickness = new Thickness(0),
            Padding = new Thickness(32, 8, 8, 8), MinHeight = 38, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14
        };
        AutomationProperties.SetName(query, "搜索菜谱");
        searchField.Children.Add(query);
        searchField.Children.Add(searchIcon);
        var placeholder = Theme.Text("搜索菜谱", 14, Theme.Muted);
        placeholder.Margin = new Thickness(33, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.IsHitTestVisible = false;
        searchField.Children.Add(placeholder);
        query.TextChanged += (_, _) =>
        {
            placeholder.Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilter();
        };
        search.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(10), Background = Theme.Surface, BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1), Child = searchField
        });
        toolbar.Children.Add(search);

        var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 9) };
        foreach (var label in new[] { "全部", "煮锅", "烤箱", "榨汁机", "自由烹饪", "特殊获取", "旧版待核实" })
            filters.Children.Add(FilterButton(label));
        toolbar.Children.Add(filters);
        resultCount.Margin = new Thickness(0, 1, 0, 9);
        toolbar.Children.Add(resultCount);
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);

        results.Children.Add(cards);
        more = Theme.Button("加载更多", (_, _) => AppendCards(), Theme.Secondary);
        more.HorizontalAlignment = HorizontalAlignment.Center;
        more.Margin = new Thickness(0, 8, 0, 18);
        results.Children.Add(more);
        scroller = new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroller.ScrollChanged += (_, change) =>
        {
            if (change.ViewportWidthChange != 0)
                cards.Columns = Math.Clamp((int)((scroller.ViewportWidth + 10) / 205), 1, 5);
        };
        StyleScrollBar(scroller);
        Children.Add(scroller);
        ApplyFilter();
    }

    private static void StyleScrollBar(ScrollViewer viewer)
    {
        viewer.Resources["ScrollThumb"] = Theme.Muted;
        const string markup = """
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                   xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type ScrollBar}">
                <Setter Property="Width" Value="10"/>
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="{x:Type ScrollBar}">
                            <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="Vertical"
                                   Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}"
                                   ViewportSize="{TemplateBinding ViewportSize}"
                                   Value="{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
                                <Track.DecreaseRepeatButton>
                                    <RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False">
                                        <RepeatButton.Template>
                                            <ControlTemplate TargetType="{x:Type RepeatButton}"><Border Background="Transparent"/></ControlTemplate>
                                        </RepeatButton.Template>
                                    </RepeatButton>
                                </Track.DecreaseRepeatButton>
                                <Track.Thumb>
                                    <Thumb>
                                        <Thumb.Template>
                                            <ControlTemplate TargetType="{x:Type Thumb}">
                                                <Border Background="{DynamicResource ScrollThumb}" Opacity="0.50"
                                                        CornerRadius="3" Margin="2,1"/>
                                            </ControlTemplate>
                                        </Thumb.Template>
                                    </Thumb>
                                </Track.Thumb>
                                <Track.IncreaseRepeatButton>
                                    <RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False">
                                        <RepeatButton.Template>
                                            <ControlTemplate TargetType="{x:Type RepeatButton}"><Border Background="Transparent"/></ControlTemplate>
                                        </RepeatButton.Template>
                                    </RepeatButton>
                                </Track.IncreaseRepeatButton>
                            </Track>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
            """;
        viewer.Resources[typeof(ScrollBar)] = (Style)System.Windows.Markup.XamlReader.Parse(markup);
    }

    private RadioButton FilterButton(string label)
    {
        var choice = new RadioButton
        {
            Content = label, GroupName = "RecipeFilter", Foreground = Theme.Ink, Background = Theme.Surface,
            BorderBrush = Theme.Line, FontSize = 13, Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 6, 4), IsChecked = label == filter, Cursor = Cursors.Hand
        };
        var outer = new FrameworkElementFactory(typeof(Border));
        outer.Name = "Pill";
        outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        outer.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        outer.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        outer.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        outer.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        outer.AppendChild(content);
        var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = outer };
        var active = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        active.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Selection, "Pill"));
        template.Triggers.Add(active);
        choice.Template = template;
        choice.Checked += (_, _) => { filter = label; ApplyFilter(); };
        return choice;
    }

    public void RefreshRecipes() => ApplyFilter();

    private void ApplyFilter()
    {
        string term = query.Text.Trim();
        var eligible = book.Entries.Where(recipe => MatchesFilter(recipe) && MatchesText(recipe, term));
        matches = eligible.GroupBy(recipe => recipe.Category)
            .SelectMany(group => group.Select((recipe, position) => (recipe, position)))
            .OrderBy(item => item.position)
            .Select(item => item.recipe)
            .ToArray();
        resultCount.Text = matches.Length > 0 ? $"{matches.Length} 道菜谱" : book.Error ?? "没有匹配的菜谱";
        cards.Children.Clear();
        shown = 0;
        AppendCards();
        scroller.ScrollToTop();
    }

    private bool MatchesFilter(Recipe recipe) => filter switch
    {
        "全部" => true,
        "自由烹饪" or "特殊获取" or "旧版待核实" => recipe.Mode == filter,
        _ => recipe.Cookware == filter
    };

    private static bool MatchesText(Recipe recipe, string term) =>
        term.Length == 0 || Contains(recipe.Name, term) || Contains(recipe.Cookware, term)
        || Contains(recipe.Category, term) || Contains(recipe.Quality, term) || Contains(recipe.Note, term)
        || (recipe.Aliases?.Any(alias => Contains(alias, term)) ?? false)
        || (recipe.Ingredients?.Any(item => Contains(item.Name, term)) ?? false);

    private static bool Contains(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private void AppendCards()
    {
        int end = Math.Min(shown + PageSize, matches.Length);
        for (; shown < end; shown++)
            cards.Children.Add(CreateCard(matches[shown]));
        more.Visibility = shown < matches.Length ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button CreateCard(Recipe recipe)
    {
        var button = Theme.Button(recipe.Name, (_, _) => openRecipe(recipe), Theme.CategoryFill(recipe.Category));
        button.Padding = new Thickness(0);
        button.Margin = new Thickness(0, 0, 10, 11);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.VerticalContentAlignment = VerticalAlignment.Stretch;
        button.BorderBrush = Theme.Line;
        button.BorderThickness = new Thickness(1);
        AutomationProperties.SetName(button, $"打开配方：{recipe.Name}");

        var templateBorder = new FrameworkElementFactory(typeof(Border));
        templateBorder.Name = "Card";
        templateBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        templateBorder.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        templateBorder.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        templateBorder.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        templateBorder.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(Button)) { VisualTree = templateBorder };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Mint, "Card"));
        template.Triggers.Add(hover);
        button.Template = template;

        var content = new StackPanel { Margin = new Thickness(13, 10, 13, 11) };
        var meta = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        var quality = QualityPill(recipe.Quality);
        DockPanel.SetDock(quality, Dock.Right);
        meta.Children.Add(quality);
        var category = Theme.Text(recipe.Category ?? "菜谱", 12, Theme.Muted, bold: true);
        category.VerticalAlignment = VerticalAlignment.Center;
        category.Margin = new Thickness(0, 0, 4, 0);
        meta.Children.Add(category);
        content.Children.Add(meta);

        var name = Theme.Text(recipe.Name, 17, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        content.Children.Add(name);
        var brief = recipe.Ingredients is { Length: > 0 }
            ? string.Join(" · ", recipe.Ingredients.Take(2).Select(item => item.Name + " " + item.Amount)) +
                (recipe.Ingredients.Length > 2 ? $" 等{recipe.Ingredients.Length}项" : "")
            : "暂无常规投料";
        var preview = Theme.Text(brief, 12, Theme.Muted);
        preview.TextWrapping = TextWrapping.NoWrap;
        preview.TextTrimming = TextTrimming.CharacterEllipsis;
        preview.Margin = new Thickness(0, 4, 0, 0);
        content.Children.Add(preview);
        var cookware = Theme.Text(recipe.Mode == "旧版待核实" ? recipe.Mode : recipe.Cookware ?? "特殊获取", 12, Theme.Muted);
        cookware.Margin = new Thickness(0, 8, 0, 0);
        content.Children.Add(cookware);
        button.Content = content;
        return button;
    }

    public static Border QualityPill(string? quality)
    {
        var (fill, ink) = quality switch
        {
            "紫色" => ("#F0E3FC", "#5C3383"),
            "金色" => ("#FFE8B8", "#714A15"),
            "待确认" => ("#EDEFF1", "#405163"),
            "不适用" => ("#E5EBF7", "#3D5379"),
            _ => ("#E4F3E9", "#265445")
        };
        return new Border
        {
            Background = Theme.Brush(fill), CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 4, 8, 4),
            Child = Theme.Text(quality ?? "品质待确认", 11, Theme.Brush(ink), true)
        };
    }
}
