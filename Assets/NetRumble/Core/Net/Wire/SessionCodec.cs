// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/Wire/MatchMessageCodec.cs at ff49202 (MIT).
#nullable enable

using System.Collections.Generic;
using System.Globalization;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>What a joining player says about itself in its identity message.</summary>
    internal readonly struct IdentityClaim
    {
        public IdentityClaim(BuildId buildId, string displayName, string xboxUserId, int shipColorId, int shipStyleId)
        {
            BuildId = buildId;
            DisplayName = displayName;
            XboxUserId = xboxUserId;
            ShipColorId = shipColorId;
            ShipStyleId = shipStyleId;
        }

        public BuildId BuildId { get; }

        public string DisplayName { get; }

        /// <summary>A claim, never proof of identity.</summary>
        public string XboxUserId { get; }

        public int ShipColorId { get; }

        public int ShipStyleId { get; }
    }

    /// <summary>One player's roster row, as the host sends it.</summary>
    internal readonly struct RosterRow
    {
        public RosterRow(
            int peerId,
            string displayName,
            string xboxUserId,
            int shipColorId,
            int shipStyleId,
            int score,
            bool isReady,
            bool inGame,
            int shipId)
        {
            PeerId = peerId;
            DisplayName = displayName;
            XboxUserId = xboxUserId;
            ShipColorId = shipColorId;
            ShipStyleId = shipStyleId;
            Score = score;
            IsReady = isReady;
            InGame = inGame;
            ShipId = shipId;
        }

        public int PeerId { get; }

        public string DisplayName { get; }

        public string XboxUserId { get; }

        public int ShipColorId { get; }

        public int ShipStyleId { get; }

        public int Score { get; }

        public bool IsReady { get; }

        public bool InGame { get; }

        public int ShipId { get; }

        /// <summary>
        /// Copies the row into a player. The local player's own row keeps its object, because
        /// the world and the screens hold that object.
        /// </summary>
        public void CopyTo(PlayerState player)
        {
            player.PeerId = PeerId;
            player.DisplayName = DisplayName;
            player.XboxUserId = XboxUserId;
            player.ShipColorId = ShipColorId;
            player.ShipStyleId = ShipStyleId;
            player.Score = Score;
            player.IsReady = IsReady;
            player.InGame = InGame;
            player.ShipId = ShipId;
        }
    }

    /// <summary>
    /// The layouts of the session, roster and match lifecycle messages. Each writer sits
    /// next to its reader, so a field added to one is plainly missing from the other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The PlayFab entity id is never sent: Party authenticates every
    /// peer itself, and nothing in a match reads it. The XBOX user id travels as a fixed
    /// eight-byte number rather than as text.
    /// </para>
    /// <para>
    /// Colour and style ids are checked against the palette and the ship styles, so a bad
    /// value is dropped at the door and never indexes an array.
    /// </para>
    /// </remarks>
    internal static class SessionCodec
    {
        public const int PeerIdBytes = WireSize.Int;

        public const int AppearanceBytes = 2 * WireSize.Byte;

        public const int PeerAppearanceBytes = PeerIdBytes + AppearanceBytes;

        public const int ReadyStateBytes = PeerIdBytes + WireSize.Bool;

        public const int ScoreBytes = 3 * WireSize.Int;

        /// <summary>The longest game mode name in a match result.</summary>
        public const int MaxModeNameBytes = 32;

        // Identity: build id, display name, XBOX user id, colour, style. The build id leads
        // and is frozen, so a host can read it from any protocol version.
        public const int IdentityMin =
            WireSize.StringLength + 1 + WireSize.StringLength + WireSize.ULong + AppearanceBytes;

        public const int IdentityMax = IdentityMin - 1 + BuildId.MaxLength + NetProtocol.MaxDisplayNameBytes;

        // Refusal: reason, then the host's build id. Frozen.
        public const int RefusalMin = WireSize.Byte + WireSize.StringLength;

        public const int RefusalMax = RefusalMin + BuildId.MaxLength;

        // Roster row: peer, name, XBOX user id, colour, style, score, ready, in game, ship id.
        public const int RosterEntryMin = PeerIdBytes + WireSize.StringLength + WireSize.ULong + AppearanceBytes
            + WireSize.Int + (2 * WireSize.Bool) + WireSize.Int;

        public const int RosterEntryMax = RosterEntryMin + NetProtocol.MaxDisplayNameBytes;

        // Result: reason, mode name, elapsed, count, then for each standing: peer, name,
        // score, placement.
        private const int StandingMin = PeerIdBytes + WireSize.StringLength + WireSize.Int + WireSize.Byte;

        public const int MatchCompletedMin =
            WireSize.Byte + WireSize.StringLength + WireSize.Float + WireSize.Byte + StandingMin;

        public const int MatchCompletedMax = WireSize.Byte
            + WireSize.StringLength
            + MaxModeNameBytes
            + WireSize.Float
            + WireSize.Byte
            + (NetProtocol.MaxPlayers * (StandingMin + NetProtocol.MaxDisplayNameBytes));

        // --- Identity (frozen prefix) ------------------------------------------

        public static void WriteIdentity(ref MessageWriter writer, BuildId buildId, PlayerState local)
        {
            writer.WriteString(buildId.Value, BuildId.MaxLength);
            writer.WriteString(local.DisplayName, NetProtocol.MaxDisplayNameBytes);
            writer.WriteULong(XuidToWire(local.XboxUserId));
            WriteAppearance(ref writer, local.ShipColorId, local.ShipStyleId);
        }

        public static bool TryReadIdentity(ref MessageReader reader, out IdentityClaim claim)
        {
            claim = default;

            if (!TryReadBuildId(ref reader, out var buildId)
                || !reader.TryReadString(NetProtocol.MaxDisplayNameBytes, out var displayName)
                || !reader.TryReadULong(out var xuid)
                || !TryReadAppearance(ref reader, out var colorId, out var styleId))
            {
                return false;
            }

            claim = new IdentityClaim(buildId, displayName, XuidFromWire(xuid), colorId, styleId);
            return true;
        }

        // --- Refusal (frozen) ---------------------------------------------------

        public static void WriteJoinRefused(ref MessageWriter writer, JoinRefusalReason reason, BuildId hostBuild)
        {
            writer.WriteByte((byte)reason);
            writer.WriteString(hostBuild.Value, BuildId.MaxLength);
        }

        /// <summary>Reads a refusal from a host on this protocol version.</summary>
        public static bool TryReadJoinRefused(
            ref MessageReader reader,
            out JoinRefusalReason reason,
            out BuildId hostBuild)
        {
            reason = default;
            hostBuild = default;

            if (!reader.TryReadByte(out var raw)
                || raw < (byte)JoinRefusalReason.MatchInProgress
                || raw > (byte)JoinRefusalReason.MatchAlreadyStarted
                || !TryReadHostBuild(ref reader, out hostBuild))
            {
                return false;
            }

            reason = (JoinRefusalReason)raw;
            return true;
        }

        /// <summary>
        /// Reads a refusal from a host on another protocol version. Its reason can be one that
        /// this version does not know, so the reason is skipped: the versions already differ.
        /// </summary>
        public static bool TryReadOtherVersionRefusal(ref MessageReader reader, out BuildId hostBuild)
        {
            hostBuild = default;
            return reader.TryReadByte(out _) && TryReadHostBuild(ref reader, out hostBuild);
        }

        /// <summary>
        /// Reads the host's build in a refusal. The build only informs the player, so a text
        /// that is not a build ID reads as a missing build, and the refusal still counts.
        /// </summary>
        private static bool TryReadHostBuild(ref MessageReader reader, out BuildId hostBuild)
        {
            hostBuild = default;

            if (!reader.TryReadString(BuildId.MaxLength, out var text))
            {
                return false;
            }

            _ = BuildId.TryCreate(text, out hostBuild);
            return true;
        }

        // --- Roster -------------------------------------------------------------

        public static void WriteRosterEntry(ref MessageWriter writer, PlayerState player)
        {
            writer.WriteInt(player.PeerId);
            writer.WriteString(player.DisplayName, NetProtocol.MaxDisplayNameBytes);
            writer.WriteULong(XuidToWire(player.XboxUserId));
            WriteAppearance(ref writer, player.ShipColorId, player.ShipStyleId);
            writer.WriteInt(player.Score);
            writer.WriteBool(player.IsReady);
            writer.WriteBool(player.InGame);
            writer.WriteInt(player.ShipId);
        }

        public static bool TryReadRosterEntry(ref MessageReader reader, out RosterRow row)
        {
            row = default;

            if (!TryReadPeerId(ref reader, out var peerId)
                || !reader.TryReadString(NetProtocol.MaxDisplayNameBytes, out var displayName)
                || !reader.TryReadULong(out var xuid)
                || !TryReadAppearance(ref reader, out var colorId, out var styleId)
                || !reader.TryReadInt(out var score)
                || score < 0
                || !reader.TryReadBool(out var isReady)
                || !reader.TryReadBool(out var inGame)
                || !reader.TryReadInt(out var shipId)
                || shipId < 0)
            {
                return false;
            }

            row = new RosterRow(
                peerId,
                displayName,
                XuidFromWire(xuid),
                colorId,
                styleId,
                score,
                isReady,
                inGame,
                shipId);
            return true;
        }

        // --- Small session messages --------------------------------------------

        public static void WriteAppearance(ref MessageWriter writer, int colorId, int styleId)
        {
            writer.WriteByte((byte)colorId);
            writer.WriteByte((byte)styleId);
        }

        public static bool TryReadAppearance(ref MessageReader reader, out int colorId, out int styleId)
        {
            colorId = 0;
            styleId = 0;

            if (!reader.TryReadByte(out var color)
                || !reader.TryReadByte(out var style)
                || !IsValidAppearance(color, style))
            {
                return false;
            }

            colorId = color;
            styleId = style;
            return true;
        }

        /// <summary>Whether a colour and a style name a palette entry and a ship style.</summary>
        public static bool IsValidAppearance(int colorId, int styleId)
            => colorId >= 0
                && colorId < TuningLibrary.Palette.Size
                && styleId >= (int)ShipType.Ship0
                && styleId <= (int)ShipType.Ship3;

        /// <summary>Reads a peer id. Players have positive ids; bots never go on the wire.</summary>
        public static bool TryReadPeerId(ref MessageReader reader, out int peerId)
            => reader.TryReadInt(out peerId) && peerId > 0;

        public static bool TryReadGameMode(ref MessageReader reader, out GameModeType mode)
        {
            var ok = reader.TryReadByte(out var raw) && raw == (byte)GameModeType.Deathmatch;
            mode = ok ? (GameModeType)raw : default;
            return ok;
        }

        // --- Match lifecycle ----------------------------------------------------

        /// <summary>Reads a match state. Only single states travel, never a mask.</summary>
        public static bool TryReadMatchState(ref MessageReader reader, out MatchState state)
        {
            state = MatchState.Loading;

            if (!reader.TryReadByte(out var raw))
            {
                return false;
            }

            state = (MatchState)raw;

            return state == MatchState.Loading
                || state == MatchState.PlayersJoining
                || state == MatchState.WarmingUp
                || state == MatchState.Starting
                || state == MatchState.Running
                || state == MatchState.MatchComplete;
        }

        public static bool TryReadCountdown(ref MessageReader reader, out int secondsRemaining)
            => reader.TryReadInt(out secondsRemaining) && secondsRemaining >= 0;

        public static bool TryReadMatchClock(ref MessageReader reader, out float elapsed)
            => reader.TryReadFloat(out elapsed) && elapsed >= 0.0f;

        public static void WriteScore(ref MessageWriter writer, int peerId, int score, int delta)
        {
            writer.WriteInt(peerId);
            writer.WriteInt(score);
            writer.WriteInt(delta);
        }

        public static bool TryReadScore(ref MessageReader reader, out int peerId, out int score, out int delta)
        {
            score = 0;
            delta = 0;

            return TryReadPeerId(ref reader, out peerId)
                && reader.TryReadInt(out score)
                && score >= 0
                && reader.TryReadInt(out delta);
        }

        public static void WriteMatchCompleted(ref MessageWriter writer, MatchResult result)
        {
            writer.WriteByte((byte)result.Reason);
            writer.WriteString(result.GameMode, MaxModeNameBytes);
            writer.WriteFloat(result.Elapsed);
            writer.WriteCount8(result.Standings.Count);

            for (var i = 0; i < result.Standings.Count; i++)
            {
                var standing = result.Standings[i];
                writer.WriteInt(standing.PeerId);
                writer.WriteString(standing.DisplayName, NetProtocol.MaxDisplayNameBytes);
                writer.WriteInt(standing.Score);
                writer.WriteByte((byte)standing.Placement);
            }
        }

        /// <summary>Reads the final result. It allocates, once per match.</summary>
        public static bool TryReadMatchCompleted(ref MessageReader reader, out MatchResult? result)
        {
            result = null;

            if (!reader.TryReadByte(out var rawReason)
                || rawReason > (byte)MatchEndReason.HostLeft
                || !reader.TryReadString(MaxModeNameBytes, out var gameMode)
                || !reader.TryReadFloat(out var elapsed)
                || elapsed < 0.0f
                || !reader.TryReadCount8(NetProtocol.MaxPlayers, StandingMin, out var count)
                || count == 0)
            {
                return false;
            }

            var standings = new List<MatchStanding>(count);

            for (var i = 0; i < count; i++)
            {
                if (!TryReadPeerId(ref reader, out var peerId)
                    || !reader.TryReadString(NetProtocol.MaxDisplayNameBytes, out var displayName)
                    || !reader.TryReadInt(out var score)
                    || !reader.TryReadByte(out var placement)
                    || placement < 1
                    || placement > count)
                {
                    return false;
                }

                standings.Add(new MatchStanding(peerId, displayName, score, placement));
            }

            result = new MatchResult((MatchEndReason)rawReason, gameMode, elapsed, standings);
            return true;
        }

        private static bool TryReadBuildId(ref MessageReader reader, out BuildId buildId)
        {
            buildId = default;
            return reader.TryReadString(BuildId.MaxLength, out var text) && BuildId.TryCreate(text, out buildId);
        }

        /// <summary>The XBOX user id as a number, or 0 for none.</summary>
        private static ulong XuidToWire(string xboxUserId)
            => ulong.TryParse(xboxUserId, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0UL;

        private static string XuidFromWire(ulong value)
            => value == 0UL ? string.Empty : value.ToString(CultureInfo.InvariantCulture);
    }
}
