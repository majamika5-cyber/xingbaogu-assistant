using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Cookbook;

enum AppearanceMode { System, Light, Dark }

sealed class DesktopSettings
{
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<AppearanceMode>() }
    };

    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public AppearanceMode Appearance { get; set; } = AppearanceMode.System;
    public double WindowWidth { get; set; } = 950;
    public double WindowHeight { get; set; } = 640;

    public static DesktopSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(FilePath), Format) ?? new()
                : new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        string temporary = FilePath + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Format));
        File.Move(temporary, FilePath, overwrite: true);
    }

    public bool IsDark => Appearance switch
    {
        AppearanceMode.Dark => true,
        AppearanceMode.Light => false,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0
    };
}


