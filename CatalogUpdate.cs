using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Cookbook;

sealed partial class RecipeBook
{
    private static readonly HttpClient CatalogClient = new()
    {
        Timeout = TimeSpan.FromSeconds(18),
        MaxResponseContentBufferSize = 2 * 1024 * 1024
    };

    public async Task<string> UpdateCatalogAsync()
    {
        const string catalogUrl = "https://raw.githubusercontent.com/majamika5-cyber/xingbaogu-assistant/main/recipes.json";
        try
        {
            byte[] download = await CatalogClient.GetByteArrayAsync(catalogUrl);
            return InstallCatalog(download);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            return "连接 GitHub 失败，请检查网络后重试。";
        }
        catch (JsonException)
        {
            return "在线菜谱数据校验失败，已保留本地菜谱。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "更新失败，请检查助手目录的写入权限。";
        }
    }

    internal string InstallCatalog(byte[] download)
    {
        var incoming = JsonSerializer.Deserialize<Recipe[]>(download, ChangeFormat);
        if (incoming is null || incoming.Length is < 150 or > 5000)
            throw new JsonException();

        var names = new HashSet<string>();
        foreach (var recipe in incoming)
        {
            if (recipe is null || CleanName(recipe.Name).Length == 0 ||
                recipe.Mode is not ("列表" or "自由烹饪" or "特殊获取" or "旧版待核实") ||
                recipe.Ingredients is null || recipe.Ingredients.Length > 16 ||
                (recipe.Ingredients.Length == 0 && recipe.Category is not ("奇迹盛宴" or "神秘菜肴")) ||
                recipe.Ingredients.Any(item => item is null || string.IsNullOrWhiteSpace(item.Name)
                    || string.IsNullOrWhiteSpace(item.Amount)) ||
                Names(recipe).Any(name => name.Length == 0 || !names.Add(name)))
                throw new JsonException();
        }

        if (File.Exists(FilePath) && File.ReadAllBytes(FilePath).SequenceEqual(download))
        {
            Reload();
            return Error ?? "菜谱库已是最新版本。";
        }

        string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, download);
            File.Move(temp, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        Reload();
        return Error ?? $"已更新 {incoming.Length} 条内置菜谱，保留 {Changes.Length} 条个人修改。";
    }
}
