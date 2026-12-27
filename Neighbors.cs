using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Cookbook;

// Gift tags and named exceptions checked against https://xbgd.pid.im/neighbors/
sealed record Neighbor(string Name, string Likes, string Dislikes, string Gifts, string Tint)
{
    public static readonly Neighbor[] All =
    [
        new("云果", "农牧装饰、绿色、红色、肥料、竹制、神秘菜肴", "黑色、塑料", "外婆菜饭、竹香苹果冰、竹子、苹果", "主食"),
        new("伊佐奇", "甲虫、黄色、街道装饰、运动、木制", "水生生物、古典", "独角仙、野趣犬屋、独角仙米面包、黄金大兜丸雕像", "汤羹"),
        new("蛮蛮", "黑色、白色、含水果、拖鞋", "辣椒、浅黄循环回收箱", "桃林侠风木人桩、桃林侠风梅花桩、专业放映机", "甜点"),
        new("萨飞里", "烧烤、棕色、藤草", "浴缸、饮品、果蔬沙拉", "拾穗麦草垛、手作虎斑猫玩偶、落日原风滚草、骄阳橙运动鞋", "烧烤"),
        new("缇卡", "毛线、木制、绿色、树生水果、农牧装饰、含水果", "学术用品、杂草", "牛油果、百果甜甜圈、果果乐实验箱、时尚黑猫眼墨镜", "饮品"),
        new("哈佩诺", "彩色、炖菜、木制、眼镜", "玻璃、笔记本电脑", "卡拉红汁炖肉、泊光充能书柜、泊光启航氛围灯、有电充电桩", "奇迹盛宴"),
        new("热贝尔", "绿色、石制、青色、荤菜、冰箱", "素菜、古典、塑料", "流金石、轰炸大菇肉", "主食"),
        new("绵朵莉", "玩偶、蓝色、白色、连衣裙、含番茄、鲜花", "金属、海岸生物、含海鲜", "毛绒天空玩偶、杂草、眠月睡袍、云朵小饼干", "饮品"),
        new("多杰朗", "红色、橙色、浪漫、藤草、含海鲜、烧烤、头部饰品", "甲虫、金属", "牧流云制帽箱、冬虫夏草煲", "炒菜"),
        new("鹤玉", "白色、黑色、甜点、浴缸、水景", "荤菜", "得闲茶炉、鹤长生书法组、地三鲜", "甜点")
    ];

    public static readonly string[] Pending = ["格连", "艾莎莎尼", "墨尔斯", "鹊可", "幻雪", "莫白", "图图塔", "纳蕾娜"];

    public static Neighbor? Identify(string text)
    {
        var matches = All.Where(person => text.Contains(person.Name, StringComparison.Ordinal)).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public string Summary => $"喜欢　{Likes}\n\n反感　{Dislikes}\n\n偏爱礼物　{Gifts}";
}

sealed partial class LauncherWindow
{
    private static UIElement CreateNeighbors()
    {
        var layout = new DockPanel { Margin = new Thickness(24, 18, 24, 0) };
        var heading = new StackPanel();
        heading.Children.Add(Theme.Text("友邻喜好", 27, bold: true));
        var input = new TextBox
        {
            FontSize = 15, Background = Brushes.Transparent, Foreground = Theme.Ink,
            CaretBrush = Theme.Ink, BorderThickness = new Thickness(0), Padding = new Thickness(12, 9, 12, 9)
        };
        var placeholder = Theme.Text("搜索友邻、礼物或类型，如「云果」「甜点」", 14, Theme.Muted);
        placeholder.Margin = new Thickness(14, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.IsHitTestVisible = false;
        var field = new Grid();
        field.Children.Add(input);
        field.Children.Add(placeholder);
        heading.Children.Add(new Border { Background = Theme.Surface, CornerRadius = new CornerRadius(12),
            BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Child = field, Margin = new Thickness(0, 14, 0, 12) });
        DockPanel.SetDock(heading, Dock.Top);
        layout.Children.Add(heading);
        var cards = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Top };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = cards };
        layout.Children.Add(scroll);
        scroll.SizeChanged += (_, _) => cards.Columns = scroll.ActualWidth < 580 ? 1 : 2;
        void Filter()
        {
            string term = input.Text.Trim();
            placeholder.Visibility = term.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            cards.Children.Clear();
            foreach (var person in Neighbor.All.Where(n => n.Name.Contains(term) || n.Summary.Contains(term)))
            {
                var info = new StackPanel();
                var name = Theme.Text(person.Name, 19, bold: true);
                info.Children.Add(new Border { Background = Theme.CategoryFill(person.Tint), Child = name,
                    Padding = new Thickness(14, 8, 14, 8), CornerRadius = new CornerRadius(11) });
                void Row(string label, string value)
                {
                    var row = new DockPanel { Margin = new Thickness(4, 11, 4, 0) };
                    var key = Theme.Text(label, 13, Theme.Muted, true);
                    key.Width = 54;
                    row.Children.Add(key);
                    row.Children.Add(Theme.Text(value, 14));
                    info.Children.Add(row);
                }
                Row("喜欢", person.Likes);
                Row("反感", person.Dislikes);
                Row("偏爱", person.Gifts);
                var card = Card(info);
                card.Margin = new Thickness(0, 0, 10, 10);
                cards.Children.Add(card);
            }
            if (term.Length > 0)
                foreach (var name in Neighbor.Pending.Where(n => n.Contains(term)))
                    cards.Children.Add(Card(Theme.Text($"{name} · 送礼偏好资料待补", 14, Theme.Muted)));
            if (cards.Children.Count == 0)
                cards.Children.Add(Theme.Text("暂无匹配资料，试试其他友邻或礼物。", 14, Theme.Muted));
            scroll.ScrollToTop();
        }
        input.TextChanged += (_, _) => Filter();
        Filter();
        return layout;
    }
}
