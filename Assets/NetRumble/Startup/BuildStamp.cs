// The build ID of this build: the GUID that Unity gives each player build, or "editor" in the Unity Editor.
// Ported from Godot NetRumble main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// Makes the build ID of this build, once: for the main menu and the handshake.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A player build has the GUID that Unity gives each build. The bundle version is the same
    /// for every build, so it cannot tell two builds apart. The Unity Editor has no build, so
    /// its build ID is "editor", as Godot NetRumble says "unexported" when it has no build
    /// stamp.
    /// </para>
    /// <para>
    /// A build ID has at most 32 characters: letters, digits and the characters . _ + -. So the
    /// stamp drops the dashes of a GUID, and keeps its first 32 characters. A player whose GUID
    /// still cannot be a build ID gets "unknown".
    /// </para>
    /// </remarks>
    internal static class BuildStamp
    {
        /// <summary>The build ID in the Unity Editor.</summary>
        public const string EditorBuild = "editor";

        /// <summary>The build ID of a player whose GUID cannot be a build ID.</summary>
        public const string UnknownBuild = "unknown";

        /// <summary>The build ID of the running game.</summary>
        public static BuildId Make() => From(Application.isEditor, Application.buildGUID);

        /// <summary>
        /// The build ID of a game in the Unity Editor or in a player with <paramref name="buildGuid"/>.
        /// </summary>
        public static BuildId From(bool isEditor, string? buildGuid)
        {
            if (isEditor)
            {
                return Known(EditorBuild);
            }

            var text = (buildGuid ?? string.Empty).Replace("-", string.Empty);

            if (text.Length > BuildId.MaxLength)
            {
                text = text.Substring(0, BuildId.MaxLength);
            }

            return BuildId.TryCreate(text, out var build) ? build : Known(UnknownBuild);
        }

        private static BuildId Known(string text)
            => BuildId.TryCreate(text, out var build)
                ? build
                : throw new InvalidOperationException($"\"{text}\" is not a build ID.");
    }
}
