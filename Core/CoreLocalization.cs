using System.Globalization;
using System.Resources;

namespace WaveBenchPro;

/// <summary>WPF-free .resx localization lookup shared by Core and UI layers.</summary>
internal static class CoreLocalization
{
    internal static ResourceManager Resources { get; } =
        new("WaveBenchPro.Resources.Strings", typeof(CoreLocalization).Assembly);

    public static string CurrentLanguage { get; set; } = "de";

    public static bool IsEnglish =>
        string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static string GetResource(string key, string fallback = "") =>
        Resources.GetString(key, IsEnglish ? CultureInfo.GetCultureInfo("en") : CultureInfo.InvariantCulture) ?? fallback;

    public static string Format(string key, params object?[] args)
    {
        var template = GetResource(key, key);
        return string.Format(CultureInfo.CurrentCulture, template, args);
    }
}