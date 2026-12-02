// Ported from Godot NetRumble party_service.gd, nr_protocol.gd and nr_types.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>What <see cref="LobbySearch.Check"/> found about a lobby.</summary>
    /// <remarks>Zero is not a result, so an unchecked lobby never reads as compatible.</remarks>
    public enum LobbyCompatibility : byte
    {
        /// <summary>A NetRumble for Unity match on this protocol version.</summary>
        Compatible = 1,

        /// <summary>
        /// The lobby belongs to another game, such as Godot NetRumble on a shared PlayFab
        /// title.
        /// </summary>
        OtherGame = 2,

        /// <summary>The lobby has no protocol version, or a value that is not a token.</summary>
        MissingVersion = 3,

        /// <summary>The lobby's protocol version is not this build's.</summary>
        DifferentVersion = 4,
    }

    /// <summary>The result of <see cref="LobbySearch.Check"/>.</summary>
    /// <remarks>
    /// The game words a refused lobby for the player from its string table, with the lobby's
    /// version and build, so that the player can report the refusal.
    /// </remarks>
    public readonly struct LobbyCheck
    {
        private readonly string? _advertisedVersion;

        internal LobbyCheck(LobbyCompatibility compatibility, string advertisedVersion, BuildId advertisedBuild)
        {
            Compatibility = compatibility;
            _advertisedVersion = advertisedVersion;
            AdvertisedBuild = advertisedBuild;
        }

        public LobbyCompatibility Compatibility { get; }

        public bool IsCompatible => Compatibility == LobbyCompatibility.Compatible;

        /// <summary>The lobby's protocol version, or an empty string when it has none.</summary>
        public string AdvertisedVersion => _advertisedVersion ?? string.Empty;

        /// <summary>The host's build, so that a refusal can be reported. It can be empty.</summary>
        public BuildId AdvertisedBuild { get; }
    }

    /// <summary>The kind of a Quick Match lobby, in search key 4 (<see cref="LobbySearch.LobbyKindKey"/>).</summary>
    /// <remarks>
    /// The lobby of a hosted match has no kind. Zero is not a kind, so an unset value never reads as
    /// one.
    /// </remarks>
    public enum MatchmakingLobbyKind : byte
    {
        /// <summary>The group lobby of Quick Match, while the group gathers and searches.</summary>
        Staging = 1,

        /// <summary>The lobby of a match that the matchmaking service arranged.</summary>
        Arranged = 2,

        /// <summary>The group lobby after a full group started a private match in it.</summary>
        PrivateGroup = 3,
    }

    /// <summary>
    /// The lobby's search properties, and the check that refuses a lobby of another game or
    /// another protocol version before its network connects.
    /// </summary>
    /// <remarks>
    /// <para>
    /// PlayFab indexes only its reserved search keys, so each property takes one of them.
    /// Keys 1 to 4 are Godot's; key 4 holds the kind of a Quick Match lobby. Keys 5 and 6 are
    /// NetRumble for Unity's own.
    /// </para>
    /// <para>
    /// A host's lobby publishes <see cref="AdvertisedProperties"/>, plus the join code of a
    /// hosted match. A search filters on <see cref="SearchFilter"/>, so a lobby of another game
    /// does not appear. The search does not filter the protocol version. A joiner checks a lobby
    /// that it found or that an invitation named with <see cref="Check(ILobbyProperties)"/> before it joins the
    /// lobby's network, as Godot does, so that a player on another version reads why the game
    /// refuses the lobby. The identity handshake checks the version again
    /// (<see cref="PartyMatchNetwork"/>).
    /// </para>
    /// </remarks>
    public static class LobbySearch
    {
        /// <summary>The join code of a hosted match.</summary>
        public const string JoinCodeKey = "string_key1";

        /// <summary>The game mode, as Godot names it.</summary>
        public const string GameModeKey = "string_key2";

        /// <summary>The protocol version, <see cref="NetProtocol.VersionString"/>.</summary>
        public const string ProtocolVersionKey = "string_key3";

        /// <summary>
        /// The kind of a Quick Match lobby (<see cref="MatchmakingLobbyKind"/>). A hosted match's lobby has none.
        /// </summary>
        public const string LobbyKindKey = "string_key4";

        /// <summary>The game, <see cref="NetProtocol.GameId"/>. Godot has no such key.</summary>
        public const string GameIdKey = "string_key5";

        /// <summary>The host's build. It informs; it does not decide.</summary>
        public const string BuildIdKey = "string_key6";

        /// <summary>
        /// Every search key of NetRumble's lobbies, in the order of their numbers.
        /// The lobby adapter reads a lobby's search properties only for the keys that it knows,
        /// so the start-up gives it these. Each call returns a new list.
        /// </summary>
        public static IReadOnlyList<string> SearchKeys()
            => new[] { JoinCodeKey, GameModeKey, ProtocolVersionKey, LobbyKindKey, GameIdKey, BuildIdKey };

        /// <summary>
        /// The search properties of every lobby that this build hosts: the game mode, the
        /// protocol version, the game and the build.
        /// </summary>
        public static IReadOnlyList<LobbyProperty> AdvertisedProperties(GameModeType mode, BuildId buildId)
        {
            if (buildId.IsEmpty)
            {
                throw new ArgumentException("A lobby publishes this build's ID.", nameof(buildId));
            }

            return new[]
            {
                new LobbyProperty(GameModeKey, LobbyModeName(mode)),
                new LobbyProperty(ProtocolVersionKey, NetProtocol.VersionString),
                new LobbyProperty(GameIdKey, NetProtocol.GameId),
                new LobbyProperty(BuildIdKey, buildId.Value),
            };
        }

        /// <summary>
        /// The search properties of a Quick Match lobby that this build makes: the properties of
        /// every lobby of this build, and the lobby's kind.
        /// </summary>
        public static IReadOnlyList<LobbyProperty> AdvertisedProperties(
            GameModeType mode,
            BuildId buildId,
            MatchmakingLobbyKind kind)
        {
            var common = AdvertisedProperties(mode, buildId);
            var properties = new LobbyProperty[common.Count + 1];
            for (var index = 0; index < common.Count; index++)
            {
                properties[index] = common[index];
            }

            properties[common.Count] = KindProperty(kind);
            return properties;
        }

        /// <summary>The search property that names the kind of a Quick Match lobby.</summary>
        public static LobbyProperty KindProperty(MatchmakingLobbyKind kind)
            => new LobbyProperty(LobbyKindKey, KindName(kind));

        /// <summary>
        /// Reads the kind of a Quick Match lobby. False for a hosted match's lobby, which has no kind,
        /// and for a value that no kind has.
        /// </summary>
        public static bool TryReadKind(ILobbyProperties lobby, out MatchmakingLobbyKind kind)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            var value = ReadToken(lobby, LobbyKindKey);
            for (var candidate = MatchmakingLobbyKind.Staging; candidate
                <= MatchmakingLobbyKind.PrivateGroup; candidate++)
            {
                if (string.Equals(KindName(candidate), value, StringComparison.Ordinal))
                {
                    kind = candidate;
                    return true;
                }
            }

            kind = default;
            return false;
        }

        /// <summary>
        /// The properties that every lobby search must match exactly: the game. A join-code search
        /// adds the code. The protocol version is not in the search: the joiner checks it after the
        /// join of the lobby, before the lobby's network (<see cref="Check(ILobbyProperties)"/>), as Godot does.
        /// </summary>
        public static IReadOnlyList<LobbyProperty> SearchFilter() => new[]
        {
            new LobbyProperty(GameIdKey, NetProtocol.GameId),
        };

        /// <summary>
        /// Checks a lobby, from the search properties of its setup, before its network connects. The
        /// rules are those of <see cref="Check(ILobbyProperties)"/>.
        /// </summary>
        public static LobbyCheck Check(LobbySetup setup)
        {
            if (setup is null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            return Check(new SetupSearchProperties(setup));
        }

        /// <summary>
        /// Checks a lobby before its network connects. A lobby of another game, or with a
        /// missing or different protocol version, is refused. The build ID does not
        /// decide.
        /// </summary>
        public static LobbyCheck Check(ILobbyProperties lobby)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            var version = ReadToken(lobby, ProtocolVersionKey);
            _ = BuildId.TryCreate(ReadToken(lobby, BuildIdKey), out var build);

            var compatibility =
                !string.Equals(
                    ReadToken(lobby, GameIdKey),
                    NetProtocol.GameId,
                    StringComparison.Ordinal) ? LobbyCompatibility.OtherGame
                : version.Length == 0 ? LobbyCompatibility.MissingVersion
                : !NetProtocol.IsCompatible(version) ? LobbyCompatibility.DifferentVersion
                : LobbyCompatibility.Compatible;

            return new LobbyCheck(compatibility, version, build);
        }

        /// <summary>The game mode as Godot names it in the lobby: the enum key.</summary>
        private static string LobbyModeName(GameModeType mode) => mode switch
        {
            GameModeType.Deathmatch => "DEATHMATCH",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The lobby has no name for this game mode."),
        };

        /// <summary>The kind of a Quick Match lobby as Godot names it in the lobby.</summary>
        private static string KindName(MatchmakingLobbyKind kind) => kind switch
        {
            MatchmakingLobbyKind.Staging => "matchmaking_staging",
            MatchmakingLobbyKind.Arranged => "arranged",
            MatchmakingLobbyKind.PrivateGroup => "private_group",
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "A Quick Match lobby has one of three kinds."),
        };

        /// <summary>
        /// Reads one property as a token, or an empty string. A lobby is another player's
        /// data, so only a token is compared, shown or logged.
        /// </summary>
        private static string ReadToken(ILobbyProperties lobby, string key)
            => lobby.TryGetValue(key, out var value) && LobbyProperty.IsToken(value) ? value : string.Empty;

        // The search properties of a lobby's setup, read through the interface that the check takes.
        private sealed class SetupSearchProperties : ILobbyProperties
        {
            private readonly LobbySetup _setup;

            public SetupSearchProperties(LobbySetup setup) => _setup = setup;

            public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
                => _setup.TryGetSearchProperty(key, out value);
        }
    }
}
