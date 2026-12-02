// The rule for NetRumble's PlayFab adapter settings before a player build: one asset holds the title IDs that Kit
// accepts.
#nullable enable

using System.Collections.Generic;
using System.Linq;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The rule for the PlayFab adapter settings of NetRumble: one settings asset holds
    /// the PlayFab title IDs, and the PlayFab adapter accepts its values.
    /// </summary>
    /// <remarks>
    /// The PlayFab adapter checks its settings when the game creates its runtime. This rule asks the PlayFab
    /// adapter the same question before the build, through
    /// <see cref="KitSettings.TryCreateConfiguration"/>, so a missing or wrong title ID stops the
    /// build, not the game. The words of a refusal are the PlayFab adapter's own, and they name no value.
    /// </remarks>
    internal static class PlayFabSettingsRule
    {
        /// <summary>
        /// Adds a problem when NetRumble does not have exactly one settings asset, when that asset
        /// does not load, or when the PlayFab adapter refuses its values.
        /// </summary>
        /// <param name="assets">The path of each PlayFab adapter settings asset in NetRumble's
        /// Assets folder, with the asset, or null when it did not load.</param>
        /// <param name="problems">The problems of the build check.</param>
        public static void Check(IReadOnlyList<KeyValuePair<string, KitSettings?>> assets, ICollection<string> problems)
        {
            if (assets.Count == 0)
            {
                problems.Add(
                    "NetRumble has no PlayFab adapter settings asset in its Assets folder, so no asset holds the "
                        + "PlayFab title ID.");
                return;
            }

            if (assets.Count > 1)
            {
                string paths = string.Join(", ", assets.Select(asset => asset.Key));
                problems.Add(
                    $"NetRumble has {assets.Count} The PlayFab adapter settings assets ({paths}). Keep one: one asset holds the PlayFab title IDs.");
                return;
            }

            string path = assets[0].Key;
            KitSettings? settings = assets[0].Value;

            if (settings == null)
            {
                problems.Add($"The PlayFab adapter settings asset {path} does not load.");
                return;
            }

            if (!settings.TryCreateConfiguration(out _, out string problem))
            {
                problems.Add($"{problem} ({path})");
            }
        }
    }
}
