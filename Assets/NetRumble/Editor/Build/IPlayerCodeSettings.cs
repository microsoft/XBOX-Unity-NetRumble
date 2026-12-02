// The settings of a NetRumble player that decide which code it compiles, as the rules of a release build read them.
#nullable enable

using UnityEditor;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The settings of a player that decide which code it compiles: the C++
    /// configuration of IL2CPP and the scripting defines. The rules of a release build read them
    /// (<see cref="ReleaseSettings.CheckReleaseRules"/>), for a Windows player and for a console
    /// player.
    /// </summary>
    internal interface IPlayerCodeSettings
    {
        /// <summary>The name of the player in a message, such as "Windows player".</summary>
        string PlayerName { get; }

        /// <summary>The C++ configuration of IL2CPP for the player.</summary>
        Il2CppCompilerConfiguration Il2CppConfiguration { get; }

        /// <summary>True when the scripting defines of the player hold <paramref name="define"/>.</summary>
        bool HasDefine(string define);
    }
}
