// Godot NetRumble's format of a save on disk: two slots per save, each with a record of sequence, payload and SHA-256.
// The format follows Godot NetRumble game_save_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NetRumble.Platform.Storage;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The format of a save on disk, the same as Godot NetRumble's: two slots for each save, and in
    /// each slot one record with a sequence, the payload and a SHA-256.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The slots.</b> The first slot has the name of the save, such as <c>profile.json</c>,
    /// and the second slot adds <c>.alt</c>. A write puts the next sequence into the slot that does
    /// not hold the newest record. So a write that stops part way leaves the newest record whole:
    /// the reader finds a damaged record in the other slot, and it uses the intact one.
    /// </para>
    /// <para>
    /// <b>The record.</b> A record is a JSON object with exactly three members: <c>payload</c>,
    /// the game's JSON as a string; <c>sequence</c>, a whole number from 1 to
    /// <see cref="MaxSequence"/>; and <c>sha256</c>, the SHA-256 of the sequence in decimal digits,
    /// a newline and the payload, in UTF-8, as lowercase hexadecimal. The writer puts the members
    /// in this order, each on its own line after a tab, as Godot writes them.
    /// </para>
    /// <para>
    /// <b>The choice.</b> A read takes the intact record with the highest sequence. A damaged
    /// record beside an intact one is a torn write, so the reader uses the intact one. Each other
    /// problem fails the save, because the slot that cannot be used might hold the newest record:
    /// a slot that cannot be read, an intact record whose payload breaks the rules of
    /// <see cref="SavePayloads"/>, and two different records with the same sequence.
    /// </para>
    /// <para>
    /// These methods only decide, and they touch no file. <see cref="SaveFolder"/> reads and
    /// writes the slots.
    /// </para>
    /// </remarks>
    internal static class SaveEnvelope
    {
        /// <summary>The highest sequence: the largest whole number that a double holds exactly, as in Godot.</summary>
        public const long MaxSequence = 9007199254740991;

        private const string SecondSlotSuffix = ".alt";

        // UTF-8 without a byte-order mark, which refuses bytes that are not UTF-8. It keeps no state.
        private static readonly UTF8Encoding Utf8 =
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>The file name of the first slot of <paramref name="file"/>: the name of the save.</summary>
        public static string FirstSlot(SaveFile file) => SaveFiles.FileName(file);

        /// <summary>The file name of the second slot of <paramref name="file"/>.</summary>
        public static string SecondSlot(SaveFile file) => SaveFiles.FileName(file) + SecondSlotSuffix;

        /// <summary>The slot of <paramref name="file"/> that is not <paramref name="slot"/>.</summary>
        public static string OtherSlot(SaveFile file, string slot)
            => string.Equals(slot, FirstSlot(file), StringComparison.Ordinal) ? SecondSlot(file) : FirstSlot(file);

        /// <summary>The bytes of a record: the payload with its sequence and its SHA-256.</summary>
        public static byte[] Encode(long sequence, string payload)
        {
            if (sequence < 1 || sequence > MaxSequence)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sequence),
                    sequence,
                    "A sequence is from 1 to MaxSequence.");
            }

            var builder = new StringBuilder(payload.Length + 160);
            builder.Append("{\n\t\"payload\": ");
            SaveJson.AppendString(builder, payload);
            builder.Append(",\n\t\"sequence\": ").Append(sequence.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\n\t\"sha256\": \"").Append(Digest(sequence, payload)).Append("\"\n}");
            return Utf8.GetBytes(builder.ToString());
        }

        /// <summary>Reads the record in the bytes of one slot.</summary>
        /// <returns>
        /// Intact with the record, Damaged for a record that is incomplete or broken,
        /// or Failed for a payload that breaks the rules.
        /// </returns>
        public static SaveSlot Decode(SaveFile file, string slot, byte[] bytes)
        {
            if (!TryDecodeText(bytes, out var text)
                || !SaveJson.TryParse(text, out var parsed)
                || parsed is not IReadOnlyDictionary<string, object?> record
                || record.Count != 3)
            {
                return Damaged(slot);
            }

            if (!record.TryGetValue("sequence", out var sequenceValue)
                || !SaveJson.IsInteger(sequenceValue)
                || sequenceValue is not double sequenceNumber
                || sequenceNumber < 1
                || sequenceNumber > MaxSequence)
            {
                return Damaged(slot);
            }

            if (!record.TryGetValue("payload", out var payloadValue)
                || payloadValue is not string payload
                || !record.TryGetValue("sha256", out var digestValue)
                || digestValue is not string sha256)
            {
                return Damaged(slot);
            }

            var sequence = (long)sequenceNumber;

            if (!string.Equals(sha256, Digest(sequence, payload), StringComparison.Ordinal))
            {
                return Damaged(slot);
            }

            // A whole record with a payload that breaks the rules is not a torn write, so the reader does not guess.
            if (!SaveJson.TryParse(payload, out var value) || !SavePayloads.IsValid(file, value))
            {
                return SaveSlot.Failed(slot, $"{slot} contains an invalid current-format payload.");
            }

            return SaveSlot.Intact(slot, sequence, sha256, payload);
        }

        /// <summary>Picks the slot whose record a read uses, from what the reads of both slots found.</summary>
        /// <returns>
        /// The intact slot with the highest sequence, Missing when neither slot has a file, or Failed with the reason.
        /// </returns>
        public static SaveSlot Choose(SaveFile file, SaveSlot first, SaveSlot second)
        {
            var name = SaveFiles.FileName(file);
            SaveSlot? newest = null;
            string? damaged = null;

            foreach (var slot in new[] { first, second })
            {
                switch (slot.State)
                {
                    // A slot that cannot be used might hold the newest record, so the read does not guess.
                    case SaveSlotState.Failed:
                        return slot;

                    case SaveSlotState.Damaged:
                        damaged = slot.Detail;
                        break;

                    case SaveSlotState.Intact:
                        if (newest is { } current
                            && current.Sequence == slot.Sequence
                            && !string.Equals(current.Sha256, slot.Sha256, StringComparison.Ordinal))
                        {
                            return SaveSlot.Failed(name, $"{name} has conflicting save slots.");
                        }

                        if (newest is null || newest.Value.Sequence < slot.Sequence)
                        {
                            newest = slot;
                        }

                        break;
                }
            }

            if (newest is { } chosen)
            {
                return chosen;
            }

            return damaged is null ? SaveSlot.Missing(name) : SaveSlot.Failed(name, damaged);
        }

        /// <summary>
        /// Reads the payload that the game gives to a write:
        /// UTF-8 JSON that keeps the rules of <paramref name="file"/>.
        /// </summary>
        public static bool TryReadPayload(SaveFile file, ReadOnlySpan<byte> bytes, out string payload)
        {
            payload = string.Empty;

            if (!TryDecodeText(bytes, out var text)
                || !SaveJson.TryParse(text, out var value)
                || !SavePayloads.IsValid(file, value))
            {
                return false;
            }

            payload = text;
            return true;
        }

        /// <summary>The bytes of a payload that a read gives to the game: its UTF-8.</summary>
        public static byte[] PayloadBytes(string payload) => Utf8.GetBytes(payload);

        /// <summary>
        /// The SHA-256 of the sequence in decimal digits,
        /// a newline and the payload, in UTF-8, as lowercase hexadecimal.
        /// </summary>
        private static string Digest(long sequence, string payload)
        {
            var text = sequence.ToString(CultureInfo.InvariantCulture) + "\n" + payload;

            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(Utf8.GetBytes(text));
                var builder = new StringBuilder(hash.Length * 2);

                foreach (var octet in hash)
                {
                    builder.Append(octet.ToString("x2", CultureInfo.InvariantCulture));
                }

                return builder.ToString();
            }
        }

        private static bool TryDecodeText(ReadOnlySpan<byte> bytes, out string text)
        {
            try
            {
                text = Utf8.GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                text = string.Empty;
                return false;
            }
        }

        private static SaveSlot Damaged(string slot)
            => SaveSlot.Damaged(slot, $"{slot} has an incomplete or invalid save record.");
    }
}
