// The warning rule of the Editorless build: the assemblies besides the PlayFab adapter's that must compile with zero warnings.
using System;
using System.Collections.Generic;

namespace UnityBuild.Profiles;

/// <summary>
/// The warning rule: assemblies that are not the PlayFab adapter's but must compile with zero warnings too, named by prefixes
/// in profiles.json. A warning in one of them fails the profile. Unlike the PlayFab adapter, they compile without the analyzers
/// and without -doc.
/// </summary>
internal sealed record WarningRule(IReadOnlyList<string> NamePrefixes, string Source)
{
    public bool Contains(string assemblyName)
    {
        foreach (string prefix in NamePrefixes)
        {
            if (assemblyName.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
