#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Game.Fx;

namespace NetRumble.Startup
{
    internal sealed class GameplayEffectOutcomes : IGameplayEffectEvidence
    {
        public void ShipDestructionPlayed(
            GameplayEffectRole role,
            GameplayEventSource source,
            GameplayEffectViewportPosition position)
            => OutcomeLog.Write(
                "fx",
                "ship-destruction",
                "played",
                OutcomeFact.Word("role", OutcomeLog.WordOf(role.ToString())),
                OutcomeFact.Word("source", OutcomeLog.WordOf(source.ToString())),
                OutcomeFact.Word("in-view", position.IsInView ? "yes" : "no"),
                position.IsInView ? OutcomeFact.Count("vx", position.XPercent) : OutcomeFact.Word("vx", "none"),
                position.IsInView ? OutcomeFact.Count("vy", position.YPercent) : OutcomeFact.Word("vy", "none"));

        public void MatchEnded(GameplayEffectSummary summary)
        {
            var facts = new List<OutcomeFact>
            {
                OutcomeFact.Word("role", OutcomeLog.WordOf(summary.Role.ToString())),
            };

            foreach (GameplayEventType eventType in Enum.GetValues(typeof(GameplayEventType)))
            {
                foreach (GameplayEventSource source in Enum.GetValues(typeof(GameplayEventSource)))
                {
                    var count = summary.Count(eventType, source);

                    if (count > 0)
                    {
                        var key = OutcomeLog.WordOf(eventType.ToString()) + "-" + OutcomeLog.WordOf(source.ToString());
                        facts.Add(OutcomeFact.Count(key, count));
                    }
                }
            }

            if (summary.Role == GameplayEffectRole.Host)
            {
                facts.Add(OutcomeFact.Count("ship-destroyed-facts-sent", summary.ShipDestroyedFactsSent));
            }
            else if (summary.Role == GameplayEffectRole.Guest)
            {
                facts.Add(OutcomeFact.Count("ship-destroyed-facts-received", summary.ShipDestroyedFactsReceived));
                if (UnityEngine.Debug.isDebugBuild)
                {
                    facts.Add(OutcomeFact.Count("dropped-gameplay-events", summary.DroppedGameplayEventMessages));
                    facts.Add(OutcomeFact.Count("received-gameplay-events", summary.ReceivedGameplayEventMessages));
                }
            }

            OutcomeLog.Write("fx", "match-summary", "played", facts.ToArray());
        }
    }
}
