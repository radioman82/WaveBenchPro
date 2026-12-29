using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WaveBenchPro;

/// <summary>Central UI localization (German / English) backed exclusively by .resx resources.</summary>
internal static class UiLocalization
{
    private static readonly ResourceManager Resources = new("WaveBenchPro.Resources.Strings", typeof(UiLocalization).Assembly);
    private sealed record MenuOriginals(string Header, string? ToolTip, string? Gesture);
    private sealed record ControlOriginals(object? Content, string? ToolTip);

    private static readonly ConditionalWeakTable<MenuItem, MenuOriginals> MenuOriginalsMap = new();
    private static readonly ConditionalWeakTable<FrameworkElement, ControlOriginals> ControlOriginalsMap = new();
    private static readonly Lazy<Dictionary<string, string>> GermanTextToKey = new(BuildGermanTextToKeyMap);

    public static string CurrentLanguage { get; set; } = "de";
    public static bool IsEnglish => string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static string GetResource(string key, string fallback = "") =>
        Resources.GetString(key, IsEnglish ? CultureInfo.GetCultureInfo("en") : CultureInfo.InvariantCulture) ?? fallback;

    public static string Format(string key, params object?[] args)
    {
        var template = GetResource(key, key);
        return string.Format(CultureInfo.CurrentCulture, template, args);
    }

    public static string CanonicalHeader(MenuItem item)
    {
        if (MenuOriginalsMap.TryGetValue(item, out var orig)) return orig.Header;
        return item.Header as string ?? string.Empty;
    }

    private static Dictionary<string, string> BuildGermanTextToKeyMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var set = Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        if (set is null) return map;
        foreach (DictionaryEntry entry in set)
        {
            if (entry.Key is string key && entry.Value is string val && !map.ContainsKey(val))
                map[val] = key;
        }
        return map;
    }

    private static bool TryTranslateFromResx(string germanText, out string translated)
    {
        if (IsEnglish && GermanTextToKey.Value.TryGetValue(germanText, out var key))
        {
            translated = GetResource(key, germanText);
            return true;
        }
        translated = germanText;
        return false;
    }

    private static string TranslateGesture(string? gesture)
    {
        if (string.IsNullOrEmpty(gesture) || !IsEnglish) return gesture ?? string.Empty;
        return gesture
            .Replace("Strg+", "Ctrl+", StringComparison.Ordinal)
            .Replace("Umschalt+", "Shift+", StringComparison.Ordinal)
            .Replace("Entf", "Del", StringComparison.Ordinal);
    }

    public static void ApplyToMenuItems(ItemsControl root)
    {
        foreach (var entry in root.Items)
        {
            if (entry is not MenuItem item) continue;
            if (!MenuOriginalsMap.TryGetValue(item, out var orig))
            {
                orig = new MenuOriginals(item.Header as string ?? string.Empty, item.ToolTip as string, item.InputGestureText);
                MenuOriginalsMap.Add(item, orig);
            }
            item.Header = TryTranslateFromResx(orig.Header, out var enHeader) ? enHeader : orig.Header;
            if (orig.ToolTip is not null)
                item.ToolTip = TryTranslateFromResx(orig.ToolTip, out var enTip) ? enTip : orig.ToolTip;
            if (!string.IsNullOrEmpty(orig.Gesture))
                item.InputGestureText = TranslateGesture(orig.Gesture);
            ApplyToMenuItems(item);
        }
    }

    public static void ApplyControlResource(FrameworkElement? element, string contentKey, string? toolTipKey = null)
    {
        if (element is null) return;
        var text = GetResource(contentKey);
        if (element is HeaderedContentControl headered)
            headered.Header = text;
        else if (element is ContentControl contentControl)
            contentControl.Content = text;
        else if (element is TextBlock textBlock)
            textBlock.Text = text;

        if (toolTipKey is not null)
            element.ToolTip = GetResource(toolTipKey);
    }

    public static void ApplyToVisualTreeTooltips(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && fe.ToolTip is string tip && !ControlOriginalsMap.TryGetValue(fe, out _))
            {
                if (GermanTextToKey.Value.ContainsKey(tip))
                {
                    ControlOriginalsMap.Add(fe, new ControlOriginals(null, tip));
                    if (TryTranslateFromResx(tip, out var enTip)) fe.ToolTip = enTip;
                }
            }
            else if (child is FrameworkElement fe2 && ControlOriginalsMap.TryGetValue(fe2, out var orig) && orig.ToolTip is not null && orig.Content is null)
            {
                fe2.ToolTip = TryTranslateFromResx(orig.ToolTip, out var enTip2) ? enTip2 : orig.ToolTip;
            }
            if (child is Visual or Visual3D) ApplyToVisualTreeTooltips(child);
        }
    }

    public static void ApplyDialogEn(DependencyObject root)
    {
        if (!IsEnglish) return;
        if (root is Window w && TryTranslateFromResx(w.Title, out var titleEn))
            w.Title = titleEn;
        if (root is HeaderedContentControl hcc && hcc.Header is string hdr && TryTranslateFromResx(hdr, out var hdrEn))
            hcc.Header = hdrEn;
        if (root is ContentControl cc && cc.Content is string content && TryTranslateFromResx(content, out var contentEn))
            cc.Content = contentEn;
        if (root is TextBlock tb && TryTranslateFromResx(tb.Text, out var textEn))
            tb.Text = textEn;
        if (root is FrameworkElement fe && fe.ToolTip is string tip && TryTranslateFromResx(tip, out var tipEn))
            fe.ToolTip = tipEn;

        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject dep)
                ApplyDialogEn(dep);
        }
    }
}