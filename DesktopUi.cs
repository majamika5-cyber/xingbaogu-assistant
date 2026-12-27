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
    public static readonly SolidColorBrush Mint = Brush("#A1E5CD");
    public static readonly SolidColorBrush Cream = ThemedBrush("#F5F7F5");
    public static readonly SolidColorBrush Sidebar = ThemedBrush("#FAFCFA");
    public static readonly SolidColorBrush Surface = ThemedBrush("#FFFFFF");
    public static readonly SolidColorBrush Line = ThemedBrush("#DFE8E3");
    public static readonly SolidColorBrush Secondary = ThemedBrush("#EAF1ED");
    public static readonly SolidColorBrush Selection = ThemedBrush("#D5F1E6");
    public static readonly SolidColorBrush AccentInk = Brush("#203B40");
    public static readonly SolidColorBrush HeaderInk = Brush("#F5F7F5");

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
        Set(Cream, dark ? "#1D2D32" : "#F5F7F5");
        Set(Sidebar, dark ? "#19292F" : "#FAFCFA");
        Set(Surface, dark ? "#273A3E" : "#FFFFFF");
        Set(Line, dark ? "#425657" : "#DFE8E3");
        Set(Secondary, dark ? "#33494C" : "#EAF1ED");
        Set(Selection, dark ? "#365752" : "#D5F1E6");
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
    private readonly Grid dialogueSpace = new();
    private nint handle;
    private System.Drawing.Point? lastPosition;

    public nint Handle => handle;

    internal CookingDiagnostics? Log { get; set; }
    private long openedAt;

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
        card.IsVisibleChanged += (_, _) =>
        {
            if (card.IsVisible)
            {
                openedAt = Environment.TickCount64;
                Log?.Count("Opened");
                Log?.Record("Card became visible");
            }
            else Log?.Record($"Card hidden after={Environment.TickCount64 - openedAt}ms");
        };
        stack = new StackPanel();
        stack.Children.Add(question);
        stack.Children.Add(card);
        Content = stack;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            GameWindow.KeepOverlayInactive(handle);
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

    public void UpdateNeighbor(Neighbor? person, Action<Neighbor> choose)
    {
        UpdateRecipe(person?.Name ?? "选择友邻", person?.Summary ?? "姓名未确认，请点选正在对话的友邻。");
        SetQuestionLabel("查看友邻喜好");
        candidates.Visibility = Visibility.Visible;
        if (person is not null)
        {
            var change = Theme.Button("切换友邻", (_, _) => UpdateNeighbor(null, choose), Theme.Secondary);
            change.Focusable = false;
            change.Margin = new Thickness(0, 8, 0, 0);
            candidates.Children.Add(change);
            return;
        }
        var list = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var item in Neighbor.All)
        {
            var button = Theme.Button(item.Name, (_, _) => choose(item), Theme.Secondary);
            button.Margin = new Thickness(2);
            button.Padding = new Thickness(2, 5, 2, 5);
            button.Focusable = false;
            list.Children.Add(button);
        }
        candidates.Children.Add(list);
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
        var button = Theme.Button("查看配方", (_, _) =>
        {
            Log?.Count("Clicks");
            Log?.Record(card.IsVisible ? "Click: collapse" : "Click: expand");
            card.Visibility = card.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }, Brushes.Transparent);
        button.Width = 39;
        button.Height = 40;
        button.Padding = new Thickness(0);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Focusable = false;

        var art = new Grid { Width = 38, Height = 38 };
        var normal = Theme.Brush("#268676");
        var hover = Theme.Brush("#176659");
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
            Fill = Theme.Brush("#FFE1A3"), Stroke = Theme.Brush("#286255"), StrokeThickness = 0.8,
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

    internal bool Expanded => card.IsVisible;

    internal void DisplayOrder(DrawingRectangle bounds, OrderSlot slot)
    {
        if (IsVisible) return;
        SetQuestionLabel("查看星订单配方");
        Opacity=0;
        Show();
        var dpi=VisualTreeHelper.GetDpi(this);
        int x=bounds.X+(int)Math.Round(slot.Button.X*bounds.Width/720.0);
        int y=bounds.Y+(int)Math.Round(slot.Button.Y*bounds.Height/405.0);
        double unit=slot.Title.Width*bounds.Width/720.0;
        double size=Math.Min(40*dpi.DpiScaleX,unit*.245);
        double scale=size/(40*dpi.DpiScaleX);
        question.LayoutTransform=new ScaleTransform(scale,scale);
        double width=Math.Min(265*dpi.DpiScaleX,unit*1.94);
        double cardScale=Math.Min(1,width/(210*dpi.DpiScaleX));
        card.LayoutTransform=new ScaleTransform(cardScale,cardScale);
        card.Width=width/(dpi.DpiScaleX*cardScale);
        int left=Math.Clamp((int)(x-width*.81),bounds.Left+2,bounds.Right-(int)Math.Ceiling(width)-3);
        int top=(int)(y-size/2);
        question.Margin=new Thickness(Math.Max(0,(x-left-size/2)/dpi.DpiScaleX),0,0,0);
        card.Margin=new Thickness(0,2,0,0);
        cardScroll.MaxHeight=Math.Clamp((bounds.Bottom-top-size-8)/(dpi.DpiScaleY*cardScale)-32,55,220);
        Place(new System.Drawing.Point(left,top));
        Log?.Count("OverlayRequests");
        Log?.Record($"Order button center={x},{y}");
    }

    public void Display(DrawingRectangle bounds, DialogueBox? dialogue = null)
    {
        // Position in the open space between the left panel and right-edge controls.
        if (bounds.Width < ScreenVision.Reference.Width || bounds.Height < ScreenVision.Reference.Height)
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
        if (dialogue is DialogueBox box)
        {
            int x = bounds.X + (int)(bounds.Width * (box.Right + 6) / 720.0);
            int y = bounds.Y + (int)(bounds.Height * (box.Label.Y + 13) / 405.0);
            // Reserve space above the anchor. Opening or resizing the card must not move the button.
            if (dialogueSpace.Children.Count == 0)
            {
                stack.Children.Remove(card);
                dialogueSpace.Children.Add(card);
                stack.Children.Insert(0, dialogueSpace);
                card.VerticalAlignment = VerticalAlignment.Bottom;
                card.Margin = new Thickness(0, 0, 0, 7);
            }
            double center = x + question.Width * dpi.DpiScaleX / 2;
            double width = Math.Min(265, (bounds.Width - 16) / dpi.DpiScaleX);
            int left = Math.Clamp((int)Math.Round(center - width * dpi.DpiScaleX / 2),
                bounds.Left + 6, bounds.Right - (int)Math.Ceiling(width * dpi.DpiScaleX) - 6);
            double scale = Math.Min(1, (y - bounds.Top - 10) / (270 * dpi.DpiScaleY));
            int top = Math.Max(bounds.Top + 6, y - (int)Math.Ceiling(350 * dpi.DpiScaleY));
            dialogueSpace.Height = (y - top) / dpi.DpiScaleY;
            dialogueSpace.Width = width;
            question.Margin = new Thickness((x - left) / dpi.DpiScaleX, 0, 0, 0);
            card.Width = width / scale;
            card.LayoutTransform = new ScaleTransform(scale, scale);
            cardScroll.MaxHeight = (dialogueSpace.Height - 8) / scale - 31;
            Place(new System.Drawing.Point(left, top));
            return;
        }
        if (dialogueSpace.Children.Count != 0)
        {
            CloseCard();
            stack.Children.Remove(dialogueSpace);
            dialogueSpace.Children.Remove(card);
            stack.Children.Add(card);
            card.VerticalAlignment = VerticalAlignment.Stretch;
        }
        stack.Orientation = Orientation.Vertical;
        question.Margin = new Thickness(0);
        card.Margin = new Thickness(0, 5, 3, 3);
        card.LayoutTransform = Transform.Identity;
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
        Place(position);
    }

    private void Place(System.Drawing.Point position)
    {
        if (position != lastPosition)
        {
            GameWindow.PlaceOverlay(handle, position.X, position.Y);
            Log?.Record($"Overlay position x={position.X} y={position.Y} DPI={VisualTreeHelper.GetDpi(this).PixelsPerInchX:F0}");
            lastPosition = position;
        }
        Opacity = 1;
    }
}
