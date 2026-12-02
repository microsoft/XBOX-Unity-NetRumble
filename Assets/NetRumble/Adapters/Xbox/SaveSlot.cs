// What a read found in one slot of a save, or which slot of a save holds the newest intact record.
#nullable enable

using System;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>The state of one slot of a save, or of the choice between the two slots.</summary>
    /// <remarks>Zero is not a state, so an unset slot never reads as intact.</remarks>
    internal enum SaveSlotState : byte
    {
        /// <summary>The slot has no file.</summary>
        Missing = 1,

        /// <summary>The slot holds a whole record, and its payload keeps the rules.</summary>
        Intact = 2,

        /// <summary>
        /// The record of the slot is incomplete or broken, as a write that stopped part way leaves
        /// it. The other slot can still hold the save.
        /// </summary>
        Damaged = 3,

        /// <summary>
        /// The save cannot be used, and the game does not guess: a file that cannot be read, a
        /// payload that breaks the rules, two different records with one sequence, or a damaged
        /// slot with no intact slot beside it.
        /// </summary>
        Failed = 4,
    }

    /// <summary>What a read found in one slot of a save: its state, and the record of an intact slot.</summary>
    internal readonly struct SaveSlot
    {
        private readonly string? _sha256;
        private readonly string? _payload;
        private readonly string? _detail;

        private SaveSlot(
            SaveSlotState state,
            string name,
            long sequence,
            string? sha256,
            string? payload,
            string? detail)
        {
            State = state;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Sequence = sequence;
            _sha256 = sha256;
            _payload = payload;
            _detail = detail;
        }

        public SaveSlotState State { get; }

        /// <summary>
        /// The file name of the slot, such as <c>profile.json.alt</c>. For a failed choice, the file name of the save.
        /// </summary>
        public string Name { get; }

        /// <summary>The sequence of an intact record. Zero otherwise.</summary>
        public long Sequence { get; }

        /// <summary>The SHA-256 of an intact record, in lowercase hexadecimal. Empty otherwise.</summary>
        public string Sha256 => _sha256 ?? string.Empty;

        /// <summary>The payload of an intact record: the game's JSON. Empty otherwise.</summary>
        public string Payload => _payload ?? string.Empty;

        /// <summary>
        /// Why the slot or the save cannot be used, for the log only. It names files, never a folder.
        /// </summary>
        public string Detail => _detail ?? string.Empty;

        public static SaveSlot Missing(string name) => new SaveSlot(SaveSlotState.Missing, name, 0, null, null, null);

        public static SaveSlot Intact(string name, long sequence, string sha256, string payload)
            => new SaveSlot(SaveSlotState.Intact, name, sequence, sha256, payload, null);

        public static SaveSlot Damaged(string name, string detail)
            => new SaveSlot(SaveSlotState.Damaged, name, 0, null, null, detail);

        public static SaveSlot Failed(string name, string detail)
            => new SaveSlot(SaveSlotState.Failed, name, 0, null, null, detail);
    }
}
