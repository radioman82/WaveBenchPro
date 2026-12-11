using System.Windows;
using System.Windows.Media;

namespace WellenEditor;

internal static class UiTheme
{
    internal static bool IsDark { get; private set; }
    private static readonly string[] Keys = ["Surface", "Panel", "Raised", "Hover", "Line", "Accent", "AccentLight", "AccentDark", "Text", "Muted", "WaveSurface"];
    private static readonly string[] Light = ["#E9F1F8", "#F7FAFD", "#DCE8F1", "#CCDFEF", "#B8CDDF", "#367FAF", "#34526B", "#CFDFEB", "#344C63", "#5E768A", "#FFFFFF"];
    private static readonly string[] Dark = ["#192330", "#202D3B", "#2B3D50", "#354E67", "#465F78", "#438FC1", "#BDDCF4", "#304D68", "#E6EDF5", "#ACBFD2", "#111C27"];
    internal static void Apply(bool dark)
    {
        IsDark = dark;
        if (Application.Current is not { } app) return;
        for (var index = 0; index < Keys.Length; index++) app.Resources[Keys[index]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString((dark ? Dark : Light)[index]));
    }
    internal static Brush Brush(string key)
    {
        if (Application.Current?.TryFindResource(key) is Brush existing) return existing;
        var index = Array.IndexOf(Keys, key);
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString((IsDark ? Dark : Light)[index < 0 ? 8 : index]));
    }
    internal static Color Adapt(Color light)
    {
        if (!IsDark) return light;
        var rgb = (light.R << 16) | (light.G << 8) | light.B;
        var target = rgb switch
        {
            0xFFFFFF => "#111C27",
            0xEBF3F9 or 0xECF4FA or 0xF2F7FB => "#233344",
            0xD3E5F2 or 0xDFECF6 => "#304D68",
            0x344C63 or 0x34526B or 0x40566C => "#E6EDF5",
            0x7A919E or 0x5E768A => "#ACBFD2",
            0xBACFDE or 0xD2E1EC or 0xD5E3EE or 0xBDD0DE or 0xB8CDDF => "#405B74",
            0xDCE8F1 or 0xE9F1F8 or 0xDCEAF3 or 0xE8F0F6 or 0xDBE8F1 => "#233344",
            0xA9BFD0 or 0xD5E2EC or 0xBED2E1 or 0xB3C9DA => "#405B74",
            0x356991 or 0x236C9D => "#7ECDFC",
            _ => null
        };
        return target is null ? light : (Color)ColorConverter.ConvertFromString(target);
    }
}
