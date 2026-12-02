using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The answers of the Xbox privacy check for voice and text, one for each confirmed XUID.
    // Every remote chat control with that XUID uses the same answer, so a newer answer for the
    // XUID reaches all of them. Godot NetRumble also keeps one answer for each XUID (6db9e8e:
    // scripts/services/privacy_service.gd, lines 105-131). The table has a fixed size. Use it on the main thread only.
    internal sealed class XboxPermissionAnswers
    {
        private readonly Entry[] _entries;

        // Allocates the table here, at setup.
        internal XboxPermissionAnswers(int capacity)
        {
            _entries = new Entry[capacity];
        }

        internal int Capacity
        {
            [HotPath]
            get => _entries.Length;
        }

        // Adds an entry without an answer for the XUID, unless the table has one.
        // When the table is full, it first frees the entries whose XUID no confirmed player has.
        [HotPath]
        internal KitResult Require(XboxUserId xboxUserId, RemoteChatPlayers players)
        {
            if (IndexOf(xboxUserId) >= 0)
            {
                return KitResult.Success;
            }

            int free = IndexOf(default);
            if (free < 0)
            {
                FreeUnused(players);
                free = IndexOf(default);
            }

            if (free < 0)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            _entries[free].XboxUserId = xboxUserId;
            return KitResult.Success;
        }

        // Gives the answer for the XUID. False when the check has not answered for it yet.
        [HotPath]
        internal bool TryRead(XboxUserId xboxUserId, out bool voicePermitted, out bool textPermitted)
        {
            int index = IndexOf(xboxUserId);
            if (index < 0 || _entries[index].Status != PrivacyStatus.Known)
            {
                voicePermitted = false;
                textPermitted = false;
                return false;
            }

            voicePermitted = _entries[index].VoicePermitted;
            textPermitted = _entries[index].TextPermitted;
            return true;
        }

        [HotPath]
        internal bool NeedsCheck(int index) => !_entries[index].XboxUserId.IsEmpty
            && _entries[index].Status == PrivacyStatus.Unknown;

        [HotPath]
        internal XboxUserId XboxUserIdAt(int index) => _entries[index].XboxUserId;

        // Changes each time the entry is freed, so that a running check can tell that its entry went away.
        [HotPath]
        internal int GenerationAt(int index) => _entries[index].Generation;

        [HotPath]
        internal void BeginCheck(int index) => _entries[index].Status = PrivacyStatus.Checking;

        [HotPath]
        internal bool IsChecking(int index, int generation) =>
            _entries[index].Generation == generation && _entries[index].Status == PrivacyStatus.Checking;

        [HotPath]
        internal void SetAnswer(int index, bool voicePermitted, bool textPermitted)
        {
            _entries[index].VoicePermitted = voicePermitted;
            _entries[index].TextPermitted = textPermitted;
            _entries[index].Status = PrivacyStatus.Known;
        }

        [HotPath]
        internal void FailCheck(int index) => _entries[index].Status = PrivacyStatus.CheckFailed;

        [HotPath]
        internal void RetryFailedChecks()
        {
            for (int index = 0; index < _entries.Length; index++)
            {
                if (_entries[index].Status == PrivacyStatus.CheckFailed)
                {
                    _entries[index].Status = PrivacyStatus.Unknown;
                }
            }
        }

        [HotPath]
        internal void Clear()
        {
            for (int index = 0; index < _entries.Length; index++)
            {
                Free(index);
            }
        }

        private int IndexOf(XboxUserId xboxUserId)
        {
            for (int index = 0; index < _entries.Length; index++)
            {
                if (_entries[index].XboxUserId == xboxUserId)
                {
                    return index;
                }
            }

            return -1;
        }

        private void FreeUnused(RemoteChatPlayers players)
        {
            for (int index = 0; index < _entries.Length; index++)
            {
                XboxUserId xboxUserId = _entries[index].XboxUserId;
                if (!xboxUserId.IsEmpty && !players.HasVerified(xboxUserId))
                {
                    Free(index);
                }
            }
        }

        private void Free(int index)
        {
            int generation = _entries[index].Generation;
            _entries[index] = default;
            _entries[index].Generation = generation + 1;
        }

        // The default value is a free place: no XUID, and no answer.
        private struct Entry
        {
            internal XboxUserId XboxUserId;
            internal PrivacyStatus Status;
            internal bool VoicePermitted;
            internal bool TextPermitted;
            internal int Generation;
        }
    }
}
