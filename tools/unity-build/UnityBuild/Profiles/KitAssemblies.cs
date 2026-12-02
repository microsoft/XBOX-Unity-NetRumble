using System;

namespace UnityBuild.Profiles;

/// <summary>
/// The PlayFab adapter's own assemblies, named by a prefix in profiles.json. A warning in one of them fails the profile,
/// and only they compile with the analyzers that the command line names.
/// </summary>
internal sealed record KitAssemblies(string NamePrefix, string Source)
{
    public bool Contains(string assemblyName)
    {
        return assemblyName.StartsWith(NamePrefix, StringComparison.Ordinal);
    }
}
