using System.IO;
using System.Text.Json;
using System.Windows.Markup;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FactoryPulse.Desktop.Services;

public sealed class Localization : ObservableObject
{
    private static readonly Dictionary<string, string[]> Texts = ReadStrings();
    private string language;

    public Localization(string defaultLanguage, string? preferencesPath = null)
    {
        PreferencesPath = preferencesPath;
        language = LoadLanguage(defaultLanguage);
    }

    private string? PreferencesPath { get; }

    public string Language
    {
        get => language;
        set
        {
            if (value is ("en" or "de") && SetProperty(ref language, value))
            {
                OnPropertyChanged(nameof(UiLanguage));
                OnPropertyChanged("Item[]");
                SaveLanguage(value);
            }
        }
    }

    public XmlLanguage UiLanguage => XmlLanguage.GetLanguage(Language == "de" ? "de-DE" : "en-US");
    public string this[string key] => Translate(key, Language == "de");

    internal static string Translate(string key, bool german) =>
        Texts.TryGetValue(key, out string[]? translations) ? translations[german ? 1 : 0] : key;

    private static Dictionary<string, string[]> ReadStrings()
    {
        using Stream stream = typeof(Localization).Assembly.GetManifestResourceStream(
            "FactoryPulse.Desktop.Resources.Strings.json") ?? throw new InvalidOperationException("Desktop resources are missing.");
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)
            ?? throw new InvalidOperationException("Desktop resources are empty.");
    }

    private string LoadLanguage(string fallback)
    {
        try
        {
            string? value = PreferencesPath is null || !File.Exists(PreferencesPath)
                ? null : File.ReadAllText(PreferencesPath).Trim();
            return value is "en" or "de" ? value : fallback;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return fallback;
        }
    }

    private void SaveLanguage(string value)
    {
        if (PreferencesPath is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesPath)!);
            File.WriteAllText(PreferencesPath, value);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Keep the currently selected language when the preferences location is unavailable.
        }
    }
}
