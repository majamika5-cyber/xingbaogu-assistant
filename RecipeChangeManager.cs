using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Cookbook;

sealed class RecipeChangeManager : Window
{
    private readonly RecipeBook book;
    private readonly StackPanel entries = new();
    private readonly TextBlock status = Theme.Text("", 13, Theme.Muted);

    public bool Changed { get; private set; }

    public RecipeChangeManager(Window owner, RecipeBook book)
    {
        this.book = book;
        Owner = owner;
        Title = "管理玩家菜谱";
        Width = Math.Min(570, Math.Max(460, owner.ActualWidth - 24));
        Height = Math.Min(470, SystemParameters.WorkArea.Height * 0.87);
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        Background = Theme.Cream;
        FontFamily = owner.FontFamily;
        var layout = new DockPanel();
        var header = RecipeDialog.Header(Title);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        var footer = new DockPanel { Margin = new Thickness(18, 8, 18, 14) };
        var close = Theme.Button("关闭", (_, _) => Close(), Theme.Secondary);
        close.IsCancel = true;
        DockPanel.SetDock(close, Dock.Right);
        footer.Children.Add(close);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(0, 0, 9, 0);
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        entries.Margin = new Thickness(18, 13, 18, 0);
        layout.Children.Add(new ScrollViewer { Content = entries, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = RecipeDialog.Frame(layout);
        RefreshList();
    }

    private void RefreshList()
    {
        entries.Children.Clear();
        status.Text = book.ChangesError ?? $"共 {book.Changes.Length} 条玩家菜谱";
        foreach (var change in book.Changes)
        {
            bool added = change.OriginalName is null;
            var row = new DockPanel();
            var action = Theme.Button(added ? "删除新增" : "恢复内置", (_, _) => Remove(change), Theme.Secondary);
            action.VerticalAlignment = VerticalAlignment.Center;
            action.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
            var label = new StackPanel();
            label.Children.Add(Theme.Text(change.Recipe.Name, 16, bold: true));
            string description = added ? "玩家新增" : $"玩家修改 · 内置菜谱：{change.OriginalName}";
            label.Children.Add(Theme.Text(description, 12, Theme.Muted));
            row.Children.Add(label);
            entries.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10), Background = Theme.CategoryFill(change.Recipe.Category),
                Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 7), Child = row
            });
        }
        if (book.Changes.Length == 0)
            entries.Children.Add(Theme.Text("还没有新增或修改的菜谱。", 14, Theme.Muted));
    }

    private void Remove(PlayerRecipeChange change)
    {
        bool added = change.OriginalName is null;
        string title = added ? "删除新增菜谱" : "恢复内置配方";
        string prompt = added ? $"删除你新增的「{change.Recipe.Name}」？" : $"将「{change.Recipe.Name}」恢复为内置配方？";
        if (MessageBox.Show(this, prompt, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes)
            return;
        try
        {
            book.RestorePlayerRecipe(change.Id);
            book.Log?.Record("Recipe restored");
            Changed = true;
            RefreshList();
        }
        catch (InvalidOperationException problem) { status.Text = problem.Message; }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { book.Log?.Record($"Restore failed {CookingDiagnostics.ErrorCode(problem)}"); status.Text = "保存失败，请检查发布目录是否可写。"; }
    }
}
