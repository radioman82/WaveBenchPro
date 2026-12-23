using System.Reflection;

namespace WaveBenchPro;

internal static class BuildIdentity
{
    internal static string InformationalVersion => typeof(BuildIdentity).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    internal static string Version => InformationalVersion.Split('+')[0];
}