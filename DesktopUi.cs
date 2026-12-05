using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using DrawingRectangle = System.Drawing.Rectangle;

namespace Cookbook;

static class Theme
{
    private static readonly Dictionary<SolidColorBrush, PaletteColor> colors = new();
    public static readonly SolidColorBrush Navy = ThemedBrush("#20353D");
    public static readonly SolidColorBrush Ink = ThemedBrush("#203536");
    public static readonly SolidColorBrush Muted = ThemedBrush("#496361");
    public static readonly SolidColorBrush Mint = Brush("#B6E2CD");
    public static readonly SolidColorBrush Cream = ThemedBrush("#F8F6EF");
    public static readonly SolidColorBrush Sidebar = ThemedBrush("#EEF0E8");
    public static readonly SolidColorBrush Surface = ThemedBrush("#FFFDF8");
    public static readonly SolidColorBrush Line = ThemedBrush("#DADFD5");
    public static readonly SolidColorBrush Secondary = ThemedBrush("#E7EEE5");
    public static readonly SolidColorBrush Selection = ThemedBrush("#D8EBDD");
    public static readonly SolidColorBrush AccentInk = Brush("#203B40");
    public static readonly SolidColorBrush HeaderInk = Brush("#F8F6EF");

    private static readonly Dictionary<string, (SolidColorBrush Brush, string Light, string Dark)> categoryTints = new()
    {
        ["炒菜"] = Tint("#E9F2E3", "#30483E"),
        ["炖菜"] = Tint("#FAEBE0", "#493D39"),
        ["烧烤"] = Tint("#F8EFD9", "#493F33"),
        ["汤羹"] = Tint("#F0EAF5", "#403C4D"),
        ["甜点"] = Tint("#F9E8EA", "#4B3B46"),
        ["饮品"] = Tint("#E2F0EF", "#30464B"),
        ["炸物"] = Tint("#F6ECDF", "#473D32"),
        ["主食"] = Tint("#EEEFE0", "#41483A"),
        ["奇迹盛宴"] = Tint("#EAEAF6", "#383E52")
    };

    private static (SolidColorBrush Brush, string Light, string Dark) Tint(string light, string dark) =>
        (ThemedBrush(light), light, dark);

    public static Brush CategoryFill(string? category) =>
        category is not null && categoryTints.TryGetValue(category, out var tint) ? tint.Brush : Surface;

    public static void Apply(bool dark)
    {
        Set(Navy, dark ? "#17292F" : "#20353D");
        Set(Ink, dark ? "#EBF2EB" : "#203536");
        Set(Muted, dark ? "#A9BFBC" : "#496361");
        Set(Cream, dark ? "#1D2D32" : "#F8F6EF");
        Set(Sidebar, dark ? "#19292F" : "#EEF0E8");
        Set(Surface, dark ? "#273A3E" : "#FFFDF8");
        Set(Line, dark ? "#425657" : "#DADFD5");
        Set(Secondary, dark ? "#33494C" : "#E7EEE5");
        Set(Selection, dark ? "#365752" : "#D8EBDD");
        foreach (var tint in categoryTints.Values)
            Set(tint.Brush, dark ? tint.Dark : tint.Light);
    }

    private static SolidColorBrush ThemedBrush(string hex)
    {
        var brush = new SolidColorBrush();
        var color = new PaletteColor { Value = Parse(hex) };
        colors.Add(brush, color);
        BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty,
            new Binding(nameof(PaletteColor.Value)) { Source = color, Mode = BindingMode.OneWay });
        return brush;
    }

    private static void Set(SolidColorBrush brush, string hex) => colors[brush].Value = Parse(hex);

    private sealed class PaletteColor : INotifyPropertyChanged
    {
        private Color value;

        public Color Value
        {
            get => value;
            set
            {
                if (this.value == value)
                    return;
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Brush(string hex) => new(Parse(hex));

    public static TextBlock Text(string text, double fontSize, Brush? color = null, bool bold = false) => new()
    {
        Text = text, FontSize = fontSize, Foreground = color ?? Ink,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap
    };

    public static Button Button(string title, RoutedEventHandler clicked, Brush? background = null)
    {
        var button = new Button
        {
            Content = title, Padding = new Thickness(15, 8, 15, 8), FontSize = 14,
            Foreground = background == Secondary ? Ink : AccentInk, Background = background ?? Mint, BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var shape = new FrameworkElementFactory(typeof(Border));
        shape.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        shape.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        shape.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        shape.AppendChild(presenter);
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = shape };
        button.MouseEnter += (_, _) => button.Opacity = 0.83;
        button.MouseLeave += (_, _) => button.Opacity = 1;
        button.Click += clicked;
        return button;
    }
}

sealed class RecipeOverlay : Window
{
    private readonly Button question;
    private readonly Border card;
    private readonly TextBlock title;
    private readonly TextBlock detail;
    private readonly StackPanel menu = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel candidates = new() { Visibility = Visibility.Collapsed };
    private readonly ScrollViewer cardScroll;
    private readonly StackPanel stack;
    private nint handle;
    private System.Drawing.Point? lastPosition;

    public nint Handle => handle;

    public RecipeOverlay()
    {
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        PreviewGotKeyboardFocus += (_, eventArgs) => eventArgs.Handled = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Microsoft YaHei UI");

        question = CreateQuestionButton();
        SetQuestionLabel("查看当前菜谱");

        title = Theme.Text("当前菜谱", 19, bold: true);
        detail = Theme.Text("", 13, Theme.Muted);
        detail.Margin = new Thickness(0, 8, 0, 0);
        var cardBody = new StackPanel();
        cardBody.Children.Add(title);
        cardBody.Children.Add(detail);
        cardBody.Children.Add(menu);
        cardBody.Children.Add(candidates);
        cardScroll = new ScrollViewer { Content = cardBody, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        card = new Border
        {
            Background = Theme.Cream, BorderBrush = Theme.Mint, BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(13), Margin = new Thickness(0, 5, 3, 3),
            Width = 280, Visibility = Visibility.Collapsed,
            Child = cardScroll
        };
        stack = new StackPanel();
        stack.Children.Add(question);
        stack.Children.Add(card);
        Content = stack;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            GameWindow.KeepOverlayInactive(handle);
            GameWindow.SetWindowDisplayAffinity(handle, 0x11);
            HwndSource.FromHwnd(handle)?.AddHook((nint hwnd, int message, nint wParam, nint lParam, ref bool handled) =>
            {
                const int mouseActivate = 0x0021;
                const int doNotActivate = 3;
                if (message != mouseActivate)
                    return 0;
                handled = true;
                return doNotActivate;
            });
        };
    }

    public void Clear()
    {
        CloseCard();
        lastPosition = null;
        Hide();
    }

    public void CloseCard()
    {
        card.Visibility = Visibility.Collapsed;
        if (cardScroll.VerticalOffset > 0)
            cardScroll.ScrollToTop();
    }

    public void UpdateRecipe(string name, string description)
    {
        title.Text = name;
        detail.Text = description;
        detail.Visibility = Visibility.Visible;
        menu.Visibility = Visibility.Collapsed;
        candidates.Visibility = Visibility.Collapsed;
        candidates.Children.Clear();
        SetQuestionLabel("查看当前菜谱");
    }

    public void UpdateSuggestions(string recognized, RecipeMatch match, bool chosenByPlayer = false)
    {
        if (match.Selected is Recipe selected)
        {
            string status = chosenByPlayer ? "已选择" : "近似匹配";
            UpdateRecipe(selected.Name, $"{status} · 识别为「{recognized}」\n\n{selected.Describe()}");
        }
        else
        {
            UpdateRecipe("确认菜谱", $"识别为「{recognized}」。请选择一道菜查看配方。");
        }

        if (match.Selected is not null && match.Candidates.Length <= 1)
            return;
        candidates.Visibility = Visibility.Visible;
        var caption = Theme.Text("相近菜谱", 12, Theme.Muted, bold: true);
        caption.Margin = new Thickness(0, 9, 0, 4);
        candidates.Children.Add(caption);
        foreach (var recipe in match.Candidates)
        {
            var choice = Theme.Button(recipe.Name, (_, _) => UpdateSuggestions(recognized,
                match with { Selected = recipe }, chosenByPlayer: true), Theme.Secondary);
            choice.HorizontalAlignment = HorizontalAlignment.Left;
            choice.Focusable = false;
            choice.Margin = new Thickness(0, 0, 0, 4);
            if (ReferenceEquals(recipe, match.Selected))
                choice.IsEnabled = false;
            candidates.Children.Add(choice);
        }
    }

    public void UpdateFreeMenu(IEnumerable<Recipe> recipes, string? error)
    {
        title.Text = "自由烹饪";
        SetQuestionLabel("查看自由烹饪菜单");
        detail.Visibility = Visibility.Collapsed;
        menu.Visibility = Visibility.Visible;
        candidates.Visibility = Visibility.Collapsed;
        candidates.Children.Clear();
        menu.Children.Clear();

        var groups = recipes.GroupBy(recipe => recipe.Cookware ?? "厨具待确认").ToArray();
        if (groups.Length == 0)
        {
            var feedback = Theme.Text(error ?? "自由烹饪菜谱尚未录入。", 13, Theme.Muted);
            feedback.Margin = new Thickness(0, 8, 0, 0);
            menu.Children.Add(feedback);
        }
        foreach (var group in groups)
        {
            var heading = Theme.Text(group.Key, 13, Theme.Muted, bold: true);
            heading.Margin = new Thickness(0, 9, 0, 3);
            menu.Children.Add(heading);
            foreach (var recipe in group)
            {
                var body = Theme.Text(recipe.Describe(), 12, Theme.Muted);
                body.Margin = new Thickness(17, 4, 0, 6);
                var item = new Expander
                {
                    Header = Theme.Text(recipe.Name, 13),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Foreground = Theme.Ink, Padding = new Thickness(0, 2, 0, 2),
                    Content = body
                };
                menu.Children.Add(item);
            }
        }
    }

    private Button CreateQuestionButton()
    {
        var button = Theme.Button("查看配方", (_, _) => card.Visibility = card.Visibility == Visibility.Visible
            ? Visibility.Collapsed : Visibility.Visible, Brushes.Transparent);
        button.Width = 39;
        button.Height = 40;
        button.Padding = new Thickness(0);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Focusable = false;

        var art = new Grid { Width = 38, Height = 38 };
        var normal = Theme.Brush("#5264BB");
        var hover = Theme.Brush("#3F50A1");
        var face = new Border
        {
            Width = 33, Height = 33, CornerRadius = new CornerRadius(17),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(2, 3, 0, 0), Background = normal,
            BorderBrush = Theme.Brush("#ECEDFF"), BorderThickness = new Thickness(1.5)
        };
        art.Children.Add(face);
        art.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M13.5 14 C13.5 11.6 15.6 10 18.5 10 C21.6 10 23.5 11.8 23.5 14.1 C23.5 16.3 21.6 17.5 20 18.5 C18.9 19.2 18.5 20.4 18.5 21.4 M18.5 26 L18.51 26"),
            Stroke = Brushes.White, StrokeThickness = 2.4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        });
        art.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M31.5 1 L33.4 5.4 L37.5 7 L33.4 8.8 L31.5 13 L29.7 8.8 L25.4 7 L29.7 5.4 Z"),
            Fill = Theme.Brush("#FFE1A3"), Stroke = Theme.Brush("#4656A5"), StrokeThickness = 0.8,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        });
        button.MouseEnter += (_, _) => { face.Background = hover; button.Opacity = 1; };
        button.MouseLeave += (_, _) => face.Background = normal;
        button.Content = art;
        return button;
    }

    private void SetQuestionLabel(string label)
    {
        ToolTipService.SetToolTip(question, "杏鲍菇助手 · " + label);
        System.Windows.Automation.AutomationProperties.SetName(question, label);
    }

    public void Display(DrawingRectangle bounds)
    {
        // Position in the open space between the left panel and right-edge controls.
        if (bounds.Width < 900 || bounds.Height < 500)
        {
            Clear();
            return;
        }
        if (!IsVisible)
        {
            Opacity = 0;
            Show();
        }
        var dpi = VisualTreeHelper.GetDpi(this);
        double availableWidth = bounds.Width * 0.52 / dpi.DpiScaleX;
        double availableHeight = bounds.Height * 0.51 / dpi.DpiScaleY;
        if (availableWidth < 185 || availableHeight < 130)
        {
            Clear();
            return;
        }
        card.Width = Math.Min(280, availableWidth - 6);
        cardScroll.MaxHeight = Math.Min(190, availableHeight - 80);
        var position = new System.Drawing.Point(bounds.X + (int)(bounds.Width * 0.35), bounds.Y + (int)(bounds.Height * 0.15));
        if (position != lastPosition)
        {
            GameWindow.PlaceOverlay(handle, position.X, position.Y);
            lastPosition = position;
        }
        Opacity = 1;
    }
}






