using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Cookbook;

sealed record PlayerRecipeChange(Guid Id, string? OriginalName, Recipe Recipe);

sealed partial class RecipeBook
{
    private static readonly JsonSerializerOptions ChangeFormat = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true
    };

    private string ChangesPath { get; } = Path.Combine(AppContext.BaseDirectory, "player-recipes.json");
    public PlayerRecipeChange[] Changes { get; private set; } = [];
    public string? ChangesError { get; private set; }

    private void ReloadChanges()
    {
        try
        {
            if (!File.Exists(ChangesPath))
            {
                Changes = [];
            }
            else
            {
                using var stream = File.OpenRead(ChangesPath);
                var changes = JsonSerializer.Deserialize<PlayerRecipeChange[]>(stream, ChangeFormat)
                    ?? throw new JsonException("Missing recipe changes.");
                if (changes.Any(change => change is null || change.Id == Guid.Empty ||
                    change.Recipe is null || CleanName(change.Recipe.Name).Length == 0 ||
                    change.Recipe.Ingredients?.Any(item => item is null || string.IsNullOrWhiteSpace(item.Name)) == true) ||
                    changes.GroupBy(change => change.Id).Any(group => group.Count() != 1) ||
                    changes.Where(change => change.OriginalName is not null)
                        .GroupBy(change => CleanName(change.OriginalName)).Any(group => group.Count() != 1))
                    throw new JsonException("Invalid recipe changes.");
                Changes = changes;
            }
            ChangesError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            ChangesError = "无法读取玩家菜谱文件（player-recipes.json）。";
        }
    }

    private void MergeEntries()
    {
        var replacements = Changes.Where(change => change.OriginalName is not null)
            .ToDictionary(change => CleanName(change.OriginalName), change => change.Recipe);
        var existing = builtIn.Select(recipe => CleanName(recipe.Name)).ToHashSet();
        Entries = builtIn.Select(recipe => replacements.TryGetValue(CleanName(recipe.Name), out var replacement) ? replacement : recipe)
            .Concat(Changes.Where(change => change.OriginalName is null || !existing.Contains(CleanName(change.OriginalName)))
                .Select(change => change.Recipe))
            .ToArray();
    }

    public void SavePlayerRecipe(Recipe? previous, Recipe recipe)
    {
        if (previous is not null && !Entries.Any(entry => ReferenceEquals(entry, previous)))
            throw new InvalidOperationException("这道菜已更新，请重新打开后再编辑。");

        var change = Changes.FirstOrDefault(item => ReferenceEquals(item.Recipe, previous));
        string? original = change is null ? previous?.Name : change.OriginalName;
        var aliases = (recipe.Aliases ?? []).Where(alias => CleanName(alias).Length != 0);
        if (original is not null && CleanName(original) != CleanName(recipe.Name))
            aliases = aliases.Append(original);
        recipe = recipe with { Aliases = aliases.DistinctBy(CleanName).ToArray() };

        var names = Names(recipe).Where(name => name.Length > 0).ToHashSet();
        // Reserve original names and aliases so a later restore can still resolve them.
        var conflict = Entries.Where(entry => !ReferenceEquals(entry, previous))
            .Concat(builtIn.Where(entry => CleanName(entry.Name) != CleanName(original)))
            .FirstOrDefault(entry => Names(entry).Any(names.Contains));
        if (conflict is not null)
            throw new InvalidOperationException($"菜名或别名与「{conflict.Name}」重复。");

        var saved = new PlayerRecipeChange(change?.Id ?? Guid.NewGuid(), original, recipe);
        var next = change is null
            ? Changes.Append(saved).ToArray()
            : Changes.Select(item => item.Id == saved.Id ? saved : item).ToArray();
        PersistChanges(next);
    }

    public void RestorePlayerRecipe(Guid id)
    {
        var changed = Changes.FirstOrDefault(change => change.Id == id);
        if (changed is null)
            return;
        if (changed.OriginalName is string original)
        {
            var restored = builtIn.FirstOrDefault(entry => CleanName(entry.Name) == CleanName(original));
            if (restored is not null)
            {
                var reserved = Names(restored).Where(name => name.Length > 0).ToHashSet();
                var conflict = Entries.FirstOrDefault(entry => !ReferenceEquals(entry, changed.Recipe) &&
                    Names(entry).Any(reserved.Contains));
                if (conflict is not null)
                    throw new InvalidOperationException($"恢复后会与「{conflict.Name}」重名，请先调整这道菜。");
            }
        }
        PersistChanges(Changes.Where(change => change.Id != id).ToArray());
    }

    private void PersistChanges(PlayerRecipeChange[] changes)
    {
        if (ChangesError is not null)
            throw new InvalidOperationException(ChangesError + " 修复文件后可重新载入。");

        string temporary = ChangesPath + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(changes, ChangeFormat));
        File.Move(temporary, ChangesPath, overwrite: true);
        Changes = changes;
        MergeEntries();
    }
}

