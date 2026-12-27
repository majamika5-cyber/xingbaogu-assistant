using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Cookbook;

sealed record Ingredient(string Name, string Amount, string? Requirement);
sealed record Recipe(string Name, string? Cookware, string? Mode, Ingredient[]? Ingredients, string? Note, string[]? Aliases, string? Category = null, string? Quality = null)
{
    public string Describe()
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(Cookware))
            lines.Add($"厨具 · {Cookware}");
        if (Ingredients is { Length: > 0 })
            lines.AddRange(Ingredients.Select(item => $"{item.Name}  {item.Amount}  {item.Requirement}".Trim()));
        else if (Category is not ("奇迹盛宴" or "神秘菜肴"))
            lines.Add("食材配方尚未录入。");
        if (Quality is not null && Quality != "不适用" && Note?.StartsWith("品质要求：", StringComparison.Ordinal) != true)
            lines.Add($"品质 · {Quality}");
        if (!string.IsNullOrWhiteSpace(Note))
            lines.Add(Note);
        return string.Join("\n", lines);
    }
}

sealed record RecipeMatch(Recipe? Selected, Recipe[] Candidates, bool IsExact = false);

sealed partial class RecipeBook
{
    internal CookingDiagnostics? Log { get; set; }
    public string FilePath { get; } = Path.Combine(AppContext.BaseDirectory, "recipes.json");
    public Recipe[] Entries { get; private set; } = [];
    private Recipe[] builtIn = [];
    private string? catalogError;
    public string? Error => catalogError ?? ChangesError;

    public void Reload()
    {
        try
        {
            using var input = File.OpenRead(FilePath);
            var recipes = JsonSerializer.Deserialize<Recipe[]>(input, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            builtIn = recipes?.Where(recipe => recipe is not null && !string.IsNullOrWhiteSpace(recipe.Name)).ToArray() ?? [];
            catalogError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            catalogError = "无法读取 recipes.json，请检查文件格式。";
        }
        ReloadChanges();
        MergeEntries();
    }

    public Recipe? Find(string title)
    {
        string clean = CleanName(title);
        if (clean.Length == 0)
            return null;
        var matches = Entries.Where(recipe => Names(recipe).Contains(clean)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public RecipeMatch Match(string title)
    {
        string clean = CleanName(title);
        if (clean.Length == 0)
            return new(null, []);

        var exact = Entries.Where(recipe => Names(recipe).Contains(clean)).Take(4).ToArray();
        if (exact.Length == 1)
            return new(exact[0], [], IsExact: true);
        if (exact.Length > 1)
            return new(null, exact);
        if (clean.Length is < 2 or > 40)
            return new(null, []);

        var closest = Entries.Where(recipe => recipe.Mode != "旧版待核实").Select(recipe => (Recipe: recipe, Score: Names(recipe).Max(name => Similarity(clean, name))))
            .Where(item => item.Score >= 0.66)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Recipe.Name, StringComparer.Ordinal)
            .Take(3)
            .ToArray();
        if (closest.Length == 0)
            return new(null, []);

        var best = closest[0];
        bool sharedFragment = closest.Count(item => Names(item.Recipe).Any(name =>
            name.Contains(clean, StringComparison.Ordinal))) > 1;
        bool standsOut = !sharedFragment && (closest.Length == 1 || best.Score - closest[1].Score >= 0.12);
        return new(standsOut ? best.Recipe : null, closest.Select(item => item.Recipe).ToArray());
    }

    private static IEnumerable<string> Names(Recipe recipe)
    {
        yield return CleanName(recipe.Name);
        if (recipe.Aliases is null)
            yield break;
        foreach (string alias in recipe.Aliases)
            yield return CleanName(alias);
    }

    private static double Similarity(string first, string second)
    {
        int length = Math.Max(first.Length, second.Length);
        if (second.Length < 2 || Math.Abs(first.Length - second.Length) > 2)
            return 0;
        if (first.Length == 2 && (second.Length != 3 || !second.Contains(first, StringComparison.Ordinal)))
            return 0;

        var edits = new int[first.Length + 1, second.Length + 1];
        for (int i = 0; i <= first.Length; i++)
            edits[i, 0] = i;
        for (int j = 0; j <= second.Length; j++)
            edits[0, j] = j;
        for (int i = 1; i <= first.Length; i++)
        for (int j = 1; j <= second.Length; j++)
        {
            int substitution = edits[i - 1, j - 1] + (first[i - 1] == second[j - 1] ? 0 : 1);
            edits[i, j] = Math.Min(substitution, Math.Min(edits[i - 1, j] + 1, edits[i, j - 1] + 1));
            if (i > 1 && j > 1 && first[i - 1] == second[j - 2] && first[i - 2] == second[j - 1])
                edits[i, j] = Math.Min(edits[i, j], edits[i - 2, j - 2] + 1);
        }

        return 1.0 - (double)edits[first.Length, second.Length] / length;
    }

    public static string CleanName(string? title) =>
        new string((title ?? "").Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).ToArray());
}
