// The kinds of NetRumble's player builds, each with the word of its build record and the build method that makes it.
#nullable enable

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The kind of a NetRumble player build: a development player or a release player,
    /// for Windows or for an XBOX console.
    /// </summary>
    internal sealed class BuildKind
    {
        /// <summary>A development player, such as the players of a test run.</summary>
        public static readonly BuildKind Development =
            new BuildKind("development", typeof(DevelopmentBuild).FullName + "." + nameof(DevelopmentBuild.Run));

        /// <summary>A release player: the player of a PC package.</summary>
        public static readonly BuildKind Release =
            new BuildKind("release", typeof(ReleaseBuild).FullName + "." + nameof(ReleaseBuild.Run));

        /// <summary>A development player for an XBOX console, for a devkit.</summary>
        public static readonly BuildKind ConsoleDevelopment =
            new BuildKind(
                "development",
                typeof(ConsoleDevelopmentBuild).FullName + "." + nameof(ConsoleDevelopmentBuild.Run));

        /// <summary>A release player for an XBOX console.</summary>
        public static readonly BuildKind ConsoleRelease =
            new BuildKind("release", typeof(ConsoleReleaseBuild).FullName + "." + nameof(ConsoleReleaseBuild.Run));

        private BuildKind(string word, string tool)
        {
            Word = word;
            Tool = tool;
        }

        /// <summary>The word of the kind in the build record.</summary>
        public string Word { get; }

        /// <summary>The build method that makes this kind, as -executeMethod names it.</summary>
        public string Tool { get; }
    }
}
