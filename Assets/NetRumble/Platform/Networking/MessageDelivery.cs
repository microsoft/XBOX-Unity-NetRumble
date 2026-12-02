// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Networking/IPartyService.cs at ff49202 (MIT).
#nullable enable

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// How the transport delivers one message. Each NetRumble message type has exactly one
    /// delivery, so no send site can choose the wrong one.
    /// </summary>
    /// <remarks>
    /// The three reliability tiers of Godot NetRumble's protocol reference
    /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md).
    /// </remarks>
    public enum MessageDelivery : byte
    {
        /// <summary>
        /// Arrives exactly once, in the order that its sender sent it. For state that a later
        /// message cannot rebuild: the roster, spawns, detonations, scores and match states.
        /// </summary>
        Reliable = 0,

        /// <summary>
        /// May be lost. Messages from one sender arrive in order: a message older than one
        /// already delivered from the same sender is dropped. The order never spans two
        /// senders. For streams that the next message replaces: snapshots, input, the clock.
        /// </summary>
        UnreliableSequenced = 1,

        /// <summary>
        /// May be lost and may arrive in any order. For one-shot effects, which carry their
        /// own position.
        /// </summary>
        Unreliable = 2,
    }
}
