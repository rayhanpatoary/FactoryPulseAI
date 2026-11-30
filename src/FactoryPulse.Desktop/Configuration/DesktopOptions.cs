namespace FactoryPulse.Desktop.Configuration;

public sealed class DesktopOptions
{
    public const string Section = "Desktop";
    public string ApiBaseUrl { get; set; } = "https://localhost:7161/";
    public string HubPath { get; set; } = "hubs/monitoring";
    public int TimeoutSeconds { get; set; } = 10;
    public int ReconnectSeconds { get; set; } = 5;
    public string Language { get; set; } = "en";

    internal static bool IsValid(DesktopOptions settings) =>
        Uri.TryCreate(settings.ApiBaseUrl, UriKind.Absolute, out Uri? address) &&
        address.Scheme == Uri.UriSchemeHttps && address.AbsolutePath == "/" &&
        address.UserInfo.Length == 0 && address.Query.Length == 0 && address.Fragment.Length == 0 &&
        settings.HubPath.StartsWith("hubs/", StringComparison.Ordinal) &&
        settings.HubPath.Split('/').All(segment => segment.Length > 0 &&
            segment.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')) &&
        settings.TimeoutSeconds is >= 1 and <= 60 && settings.ReconnectSeconds is >= 1 and <= 60 &&
        settings.Language is "en" or "de";

    internal Uri BackendUri => new(ApiBaseUrl, UriKind.Absolute);
}
