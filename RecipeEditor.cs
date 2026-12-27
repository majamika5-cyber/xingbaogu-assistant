using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cookbook;

sealed class RecipeEditor : Window
{
    private readonly TextBox name;
    private readonly ComboBox cookware;
    private readonly ComboBox category;
    private readonly ComboBox quality;
    private readonly ComboBox mode;
    private readonly TextBox aliases;
    private readonly TextBox note;
    private readonly TextBlock error = Theme.Text("", 13, Theme.Muted);
    private readonly StackPanel ingredients = new();
    private readonly List<IngredientFields> rows = new();

    private sealed record IngredientFields(Grid Layout, TextBox Name, TextBox Amount, TextBox Requirement);

    public RecipeEditor(Window owner, RecipeBook book, Recipe? previous)
    {
        Owner = owner;
        Title = previous is null ? "新增菜谱" : "编辑菜谱";
        Width = Math.Min(640, Math.Max(460, owner.ActualWidth - 24));
        Height = Math.Min(690, SystemParameters.WorkArea.Height * 0.9);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        Background = Theme.Cream;
        FontFamily = owner.FontFamily;
        RecipeDialog.InstallResources(this);

        var layout = new DockPanel();
        var header = RecipeDialog.Header(Title);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var footer = new DockPanel { Margin = new Thickness(20, 10, 20, 16) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var back = Theme.Button("取消", (_, _) => DialogResult = false, Theme.Secondary);
        back.IsCancel = true;
        back.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(back);
        var save = Theme.Button("保存菜谱", (_, _) => Save(book, previous));
        save.IsDefault = true;
        actions.Children.Add(save);
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);
        error.Margin = new Thickness(0, 0, 10, 0);
        error.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(error);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);

        var form = new StackPanel { Margin = new Thickness(20, 12, 20, 4) };
        name = Input(previous?.Name);
        form.Children.Add(Field("菜名", name));
        cookware = Picker(previous?.Cookware, ["", "煮锅", "烤箱", "榨汁机", "通用"]);
        category = Picker(previous?.Category, ["", "炒菜", "炖菜", "烧烤", "汤羹", "甜点", "饮品", "炸物", "主食", "奇迹盛宴", "神秘菜肴"]);
        form.Children.Add(Pair(Field("厨具", cookware), Field("类别", category)));
        quality = Picker(previous?.Quality ?? "待确认", ["任意品质", "紫色", "金色", "待确认", "不适用"]);
        mode = Picker(previous?.Mode ?? "列表", ["列表", "自由烹饪", "特殊获取", "待确认", "旧版待核实"]);
        form.Children.Add(Pair(Field("品质", quality), Field("烹饪方式", mode)));

        var ingredientHeader = new DockPanel { Margin = new Thickness(0, 5, 0, 6) };
        var add = Theme.Button("添加食材", (_, _) => AddIngredient(null), Theme.Secondary);
        DockPanel.SetDock(add, Dock.Right);
        ingredientHeader.Children.Add(add);
        var heading = Theme.Text("食材", 16, bold: true);
        heading.VerticalAlignment = VerticalAlignment.Center;
        ingredientHeader.Children.Add(heading);
        form.Children.Add(ingredientHeader);
        form.Children.Add(ingredients);
        if (previous?.Ingredients is { Length: > 0 } existing)
        {
            foreach (var ingredient in existing)
                AddIngredient(ingredient);
        }
        else
            AddIngredient(null);

        aliases = Input(string.Join("、", previous?.Aliases ?? []));
        form.Children.Add(Field("别名（用顿号分隔）", aliases));
        note = Input(previous?.Note);
        note.AcceptsReturn = true;
        note.TextWrapping = TextWrapping.Wrap;
        note.MinHeight = 55;
        form.Children.Add(Field("配方备注", note));

        layout.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = RecipeDialog.Frame(layout);
    }

    private void AddIngredient(Ingredient? ingredient)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Input(ingredient?.Name);
        var amount = Input(ingredient?.Amount);
        var requirement = Input(ingredient?.Requirement);
        row.Children.Add(Field("名称", title));
        var amountField = Field("用量", amount);
        Grid.SetColumn(amountField, 1);
        row.Children.Add(amountField);
        var requirementField = Field("品质或替代条件", requirement);
        Grid.SetColumn(requirementField, 2);
        row.Children.Add(requirementField);

        var fields = new IngredientFields(row, title, amount, requirement);
        var remove = Theme.Button("移除", (_, _) => { ingredients.Children.Remove(fields.Layout); rows.Remove(fields); }, Theme.Secondary);
        remove.Margin = new Thickness(8, 0, 0, 10);
        remove.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(remove, 3);
        row.Children.Add(remove);
        rows.Add(fields);
        ingredients.Children.Add(row);
    }

    private void Save(RecipeBook book, Recipe? previous)
    {
        string title = name.Text.Trim();
        if (RecipeBook.CleanName(title).Length == 0)
        {
            error.Text = "请输入菜名。";
            name.Focus();
            return;
        }
        var used = rows.Where(row => !string.IsNullOrWhiteSpace(row.Name.Text) ||
            !string.IsNullOrWhiteSpace(row.Amount.Text) || !string.IsNullOrWhiteSpace(row.Requirement.Text)).ToArray();
        if (used.Any(row => string.IsNullOrWhiteSpace(row.Name.Text)))
        {
            error.Text = "请补上食材名称，或移除这一行。";
            return;
        }
        var data = used.Select(row => new Ingredient(row.Name.Text.Trim(),
            string.IsNullOrWhiteSpace(row.Amount.Text) ? "×1" : row.Amount.Text.Trim(), EmptyToNull(row.Requirement.Text))).ToArray();
        string? recipeQuality = Choice(quality);
        string? description = EmptyToNull(note.Text);
        if (previous is not null && previous.Quality != recipeQuality && description?.StartsWith("品质要求：", StringComparison.Ordinal) == true)
        {
            string firstLine = description.Split('\n', 2)[0];
            if (previous.Note?.Split('\n', 2)[0].TrimEnd() == firstLine.TrimEnd())
                description = EmptyToNull(description[firstLine.Length..]);
        }
        var recipe = new Recipe(title, Choice(cookware), Choice(mode), data, description,
            aliases.Text.Split(['、', '，', ',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Choice(category), recipeQuality);
        try
        {
            book.SavePlayerRecipe(previous, recipe);
            book.Log?.Record("Recipe saved");
            DialogResult = true;
        }
        catch (InvalidOperationException problem) { book.Log?.Record("Recipe validation failed"); error.Text = problem.Message; }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { book.Log?.Record($"Recipe save failed {CookingDiagnostics.ErrorCode(problem)}"); error.Text = "保存失败，请检查发布目录是否可写。"; }
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string? Choice(ComboBox picker) => picker.SelectedItem is string choice && choice != "未填写" ? choice : null;

    private static TextBox Input(string? value) => new()
    {
        Text = value ?? "", MinHeight = 32, Padding = new Thickness(8, 5, 8, 5),
        Foreground = Theme.Ink, Background = Theme.Surface, CaretBrush = Theme.Ink, BorderBrush = Theme.Line
    };

    private static ComboBox Picker(string? value, string[] choices)
    {
        string selected = EmptyToNull(value) ?? "未填写";
        var labels = choices.Select(choice => EmptyToNull(choice) ?? "未填写").Append(selected).Distinct().ToArray();
        var picker = new ComboBox { ItemsSource = labels, SelectedItem = selected, MinHeight = 33 };
        LauncherWindow.StyleRecipePicker(picker);
        return picker;
    }

    private static StackPanel Field(string label, UIElement content)
    {
        var field = new StackPanel { Margin = new Thickness(0, 0, 7, 10) };
        var caption = Theme.Text(label, 12, Theme.Muted, bold: true);
        caption.Margin = new Thickness(0, 0, 0, 4);
        field.Children.Add(caption);
        field.Children.Add(content);
        return field;
    }

    private static Grid Pair(UIElement left, UIElement right)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(left);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        return row;
    }
}

static class RecipeDialog
{
    public static void InstallResources(Window dialog)
    {
        dialog.Resources["Ink"] = Theme.Ink;
        dialog.Resources["Sidebar"] = Theme.Sidebar;
        dialog.Resources["Surface"] = Theme.Surface;
        dialog.Resources["Line"] = Theme.Line;
        dialog.Resources["Select"] = Theme.Selection;
        dialog.Resources["Cream"] = Theme.Cream;
    }

    public static Border Header(string title) => new()
    {
        Padding = new Thickness(20, 15, 20, 15), Background = Theme.Navy,
        Child = Theme.Text(title, 22, Theme.HeaderInk, bold: true)
    };

    public static Border Frame(UIElement content) => new()
    {
        BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Child = content
    };
}
