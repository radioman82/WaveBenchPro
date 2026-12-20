using System;
using System.Collections.Generic;
using WellenEditor.Mcp;

namespace WellenEditor;

/// <summary>
/// Pure mapping from measured raw probe roles (VstAudioProbe) to the 6 canonical Sample Factory buckets.
/// </summary>
public static class SampleBuckets
{
    public static readonly string[] AllBuckets = ["Bass", "Pad", "Keys", "Lead", "Pluck", "Drums"];

    private static readonly Dictionary<string, string> RoleToBucket = new(StringComparer.OrdinalIgnoreCase)
    {
        ["warm-bass"] = "Bass",
        ["punchy-bass-or-kick"] = "Bass",
        ["warm-pad"] = "Pad",
        ["slow-pad-or-strings"] = "Pad",
        ["warm-keys-or-poly"] = "Keys",
        ["bright-lead-or-brass"] = "Lead",
        ["percussive-pluck"] = "Pluck",
        ["percussive-hit-or-hat"] = "Drums"
    };

    public static string? MapRoleToBucket(string? suggestedRole, bool isSilent = false)
    {
        if (isSilent || string.IsNullOrWhiteSpace(suggestedRole))
            return null;
        return RoleToBucket.TryGetValue(suggestedRole.Trim(), out var bucket) ? bucket : null;
    }

    public static string? MapProfileToBucket(InstrumentSoundProfile profile) =>
        MapRoleToBucket(profile.SuggestedRole, profile.IsSilent);
}
