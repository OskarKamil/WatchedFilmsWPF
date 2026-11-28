using System.Reflection;

namespace WatchedFilmsTracker.Source;

/// <summary>Application metadata embedded by the SDK from the project file at build time.</summary>
internal static class ProgramInformation
{
    private static readonly Assembly ApplicationAssembly = typeof(ProgramInformation).Assembly;

    public static string Name { get; } = GetRequiredAttribute<AssemblyProductAttribute>().Product;

    // The SDK may append a source revision after '+'. Keep that in the assembly for diagnostics,
    // while using the release version (including any prerelease suffix) in the UI and saved files.
    public static string Version { get; } =
        GetRequiredAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion.Split('+')[0];

    public static string DisplayVersion => $"Version {Version}";

    public static string Authors { get; } = ApplicationAssembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                                                .Single(attribute => attribute.Key == "Authors").Value
                                            ?? throw new InvalidOperationException(
                                                "The application assembly is missing its Authors metadata value.");

    public static string Copyright { get; } = GetRequiredAttribute<AssemblyCopyrightAttribute>().Copyright;

    private static T GetRequiredAttribute<T>() where T : Attribute
    {
        return ApplicationAssembly.GetCustomAttribute<T>()
               ?? throw new InvalidOperationException($"The application assembly is missing {typeof(T).Name}.");
    }
}