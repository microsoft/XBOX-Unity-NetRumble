// Keeps each match of the play flow that ends with results in the signed-in player's match history, Practice too.
// Ported from Godot NetRumble match_director.gd and services.gd.
#nullable enable

using System;
using NetRumble.Game.Profile;
using NetRumble.Platform.Identity;
using UnityEngine;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// Keeps each match of one play flow that ends with results in the signed-in player's match history: the local
    /// player's score and place, at the top of the history.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It records a match once, when the flow shows its results, and Practice matches count, as in Godot NetRumble. A
    /// match that a player never finished loading has no results, so it is not recorded.
    /// </para>
    /// <para>
    /// The history goes to the player's saves at once. When that fails, the log says so with a fixed text,
    /// the store of the history reports the failure to the game's one notice "Could Not Save", and the play goes on:
    /// the results still show, and the save keeps the history from before the match. The line names no player.
    /// </para>
    /// </remarks>
    internal sealed class MatchRecorder : IDisposable
    {
        private readonly PlayFlow _flow;
        private readonly PlatformUser _player;
        private readonly MatchHistoryStore _history;
        private MatchOutcome? _recorded;

        /// <param name="flow">The play flow, whose matches the recorder keeps.</param>
        /// <param name="player">The signed-in player, whose saves keep the history.</param>
        /// <param name="history">The store of the match history.</param>
        public MatchRecorder(PlayFlow flow, PlatformUser player, MatchHistoryStore history)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _history = history ?? throw new ArgumentNullException(nameof(history));
            _flow.Changed += OnFlowChanged;
        }

        /// <summary>Stops following the flow.</summary>
        public void Dispose() => _flow.Changed -= OnFlowChanged;

        private void OnFlowChanged()
        {
            if (_flow.State != PlayFlowState.Results
                || _flow.Outcome is not { Result: { } result } outcome
                || ReferenceEquals(outcome, _recorded))
            {
                return;
            }

            _recorded = outcome;

            if (_flow.LocalPeerId is not { } localPeerId)
            {
                return;
            }

            var recorded = _history.Record(_player, result, localPeerId);

            if (NotSavedReason(recorded) is { } reason)
            {
                Debug.LogWarning("NetRumble match history: the match is not in the saved history, because " + reason);
            }
        }

        // A value outside the enumeration is not a result. A missing value still shows as CS8509.
#pragma warning disable CS8524
        /// <summary>Why a match is not in the saved history, for the log; or null when nothing went wrong.</summary>
        private static string? NotSavedReason(MatchRecordResult recorded) => recorded switch
        {
            MatchRecordResult.Recorded => null,
            MatchRecordResult.NotInResults => null,
            MatchRecordResult.SavesNotReady => "the player's saves are not ready.",
            MatchRecordResult.ReadFailed => "the history save could not be read, so the game did not write it.",
            MatchRecordResult.WriteFailed => "the write of the history save failed. "
                + "The save keeps the history from before the match.",
        };
#pragma warning restore CS8524
    }
}
