// One folder of saves in Godot NetRumble's format: a read gives the newest intact record; a write uses the other slot.
// The reads and writes follow Godot NetRumble game_save_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using NetRumble.Platform.Storage;
using Debug = UnityEngine.Debug;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The saves in one folder, in the format of <see cref="SaveEnvelope"/>. A read gives the
    /// payload of the newest intact record of a save. A write puts the next record into the other
    /// slot of the save.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A write never touches the slot of the newest record, and it never renames a file, because
    /// a rename can delete the file that it replaces before it moves the new one. It writes the
    /// other slot, then reads that slot again through a new handle and compares the bytes. So when
    /// a write fails, the previous save stays whole.
    /// </para>
    /// <para>
    /// The first write of a save, when neither slot exists, goes to the first slot. When that write
    /// stops part way, its damaged record would make every later read fail. So while this folder
    /// stays bound, the next write may replace that damaged first slot, as long as the second slot
    /// does not exist. A new binding reads the damaged slot as a failure, and does not write over it.
    /// </para>
    /// <para>
    /// The results and the log name files, never the folder, because the path of the folder holds
    /// the player's IDs. They never hold the content of a save.
    /// </para>
    /// </remarks>
    internal sealed class SaveFolder
    {
        private const string ReadFailedText = "Could not read your saved data.";

        private const string WriteFailedText = "Could not save your data.";

        private readonly string _path;

        // The saves whose first write began while this folder was bound, and has not yet ended with Ok.
        private readonly HashSet<SaveFile> _firstWrites = new HashSet<SaveFile>();

        /// <param name="path">The absolute path of the folder. It exists.</param>
        public SaveFolder(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
        }

        /// <summary>Reads the payload of the newest intact record of <paramref name="file"/>.</summary>
        /// <returns>Ok with the payload, Missing when neither slot has a file, or Failed.</returns>
        public SaveResult Read(SaveFile file)
        {
            var latest = Latest(file);

            switch (latest.State)
            {
                case SaveSlotState.Intact:
                    return SaveResult.Loaded(SaveEnvelope.PayloadBytes(latest.Payload));

                case SaveSlotState.Missing:
                    return SaveResult.Missing();

                default:
                    return SaveResult.Failed(ReadFailedText, latest.Detail);
            }
        }

        /// <summary>Writes <paramref name="payload"/> as the next record of <paramref name="file"/>.</summary>
        /// <returns>Ok, or Failed. After a failure, the previous save is whole.</returns>
        public SaveResult Write(SaveFile file, ReadOnlySpan<byte> payload)
        {
            var name = SaveFiles.FileName(file);

            if (!SaveEnvelope.TryReadPayload(file, payload, out var text))
            {
                return SaveResult.Failed(WriteFailedText, $"{name} has an invalid save format.");
            }

            var latest = Latest(file);

            // Only the binding that began a first write may try it again over the damaged record that it left.
            if (latest.State == SaveSlotState.Failed && _firstWrites.Contains(file) && HasDamagedFirstWrite(file))
            {
                latest = SaveSlot.Missing(name);
            }

            if (latest.State != SaveSlotState.Intact && latest.State != SaveSlotState.Missing)
            {
                return SaveResult.Failed(WriteFailedText, latest.Detail);
            }

            long sequence = 1;
            var slot = SaveEnvelope.FirstSlot(file);

            if (latest.State == SaveSlotState.Intact)
            {
                if (latest.Sequence == SaveEnvelope.MaxSequence)
                {
                    return SaveResult.Failed(WriteFailedText, "The save sequence limit was reached.");
                }

                sequence = latest.Sequence + 1;
                slot = SaveEnvelope.OtherSlot(file, latest.Name);
            }
            else
            {
                _firstWrites.Add(file);
            }

            var bytes = SaveEnvelope.Encode(sequence, text);
            var path = Path.Combine(_path, slot);
            var written = WriteBytes(path, slot, bytes);

            if (written is not null)
            {
                return SaveResult.Failed(WriteFailedText, written);
            }

            if (!HasBytes(path, bytes))
            {
                return SaveResult.Failed(
                    WriteFailedText,
                    $"Could not verify the completed write to {slot}. The previous save is unchanged.");
            }

            _firstWrites.Remove(file);
            return SaveResult.Ok();
        }

        /// <summary>Reads both slots of <paramref name="file"/>, and picks the record that a read uses.</summary>
        private SaveSlot Latest(SaveFile file)
        {
            var first = ReadSlot(file, SaveEnvelope.FirstSlot(file));
            var second = ReadSlot(file, SaveEnvelope.SecondSlot(file));
            var latest = SaveEnvelope.Choose(file, first, second);

            if (latest.State == SaveSlotState.Intact)
            {
                WarnWhenDamaged(first);
                WarnWhenDamaged(second);
            }

            return latest;
        }

        /// <summary>
        /// True when the first slot of <paramref name="file"/> holds a damaged record, and the second slot has no file.
        /// </summary>
        private bool HasDamagedFirstWrite(SaveFile file)
            => ReadSlot(file, SaveEnvelope.FirstSlot(file)).State == SaveSlotState.Damaged
                && ReadSlot(file, SaveEnvelope.SecondSlot(file)).State == SaveSlotState.Missing;

        /// <summary>Reads one slot. A missing folder is a failure, not a missing save.</summary>
        private SaveSlot ReadSlot(SaveFile file, string slot)
        {
            byte[] bytes;

            try
            {
                bytes = File.ReadAllBytes(Path.Combine(_path, slot));
            }
            catch (FileNotFoundException)
            {
                return SaveSlot.Missing(slot);
            }
            catch (DirectoryNotFoundException)
            {
                return SaveSlot.Failed(slot, $"The save folder of {slot} is not accessible.");
            }
            catch (IOException exception)
            {
                return SaveSlot.Failed(slot, $"Could not read {slot} ({exception.GetType().Name}).");
            }
            catch (UnauthorizedAccessException exception)
            {
                // A folder in the place of the slot ends here too.
                return SaveSlot.Failed(slot, $"Could not read {slot} ({exception.GetType().Name}).");
            }

            return SaveEnvelope.Decode(file, slot, bytes);
        }

        /// <summary>Writes the bytes into the slot. Returns null, or the reason of the failure for the log.</summary>
        private static string? WriteBytes(string path, string slot, byte[] bytes)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                return null;
            }
            catch (IOException exception)
            {
                return $"Could not write {slot} ({exception.GetType().Name}). The previous save is unchanged.";
            }
            catch (UnauthorizedAccessException exception)
            {
                return $"Could not write {slot} ({exception.GetType().Name}). The previous save is unchanged.";
            }
        }

        /// <summary>True when the slot holds exactly <paramref name="expected"/>, read through a new handle.</summary>
        private static bool HasBytes(string path, byte[] expected)
        {
            try
            {
                return File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void WarnWhenDamaged(SaveSlot slot)
        {
            if (slot.State == SaveSlotState.Damaged)
            {
                Debug.LogWarning($"NetRumble saves: {slot.Detail} The game uses the intact slot.");
            }
        }
    }
}
