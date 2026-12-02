// Loads the player's settings from the save profile.json after a sign-in, and writes them back through the saves.
// Ported from Godot NetRumble player_profile.gd and services.gd.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;
using UnityEngine;

namespace NetRumble.Game.Profile
{
    /// <summary>How the settings of a player loaded.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum SettingsLoad : byte
    {
        /// <summary>The save held the player's settings.</summary>
        Loaded = 1,

        /// <summary>The player has no save of the settings yet, so the settings are the defaults.</summary>
        Defaults,

        /// <summary>The save has another form, so the settings are the defaults. The next save replaces it.</summary>
        Unreadable,

        /// <summary>
        /// The player's saves were not ready, or the save could not be read, so the settings are the defaults.
        /// The store then writes nothing until the next load, so the save stays as it is.
        /// </summary>
        NotRead,
    }

    /// <summary>What a commit of the settings did.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum SettingsCommit : byte
    {
        /// <summary>No change waited to be written.</summary>
        NothingWaited = 1,

        /// <summary>The changed settings are in the saves now.</summary>
        Written,

        /// <summary>The write failed, so the change is not in the saves. The save that was there stays whole.</summary>
        Failed,

        /// <summary>The saves of the player are not ready, so the change could not be written.</summary>
        NotReady,
    }

    /// <summary>
    /// Loads the settings of the signed-in player from the save <c>profile.json</c>, and writes them back through that
    /// player's saves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// After a sign-in, <see cref="Load"/> binds the store to the player and to the player's saves, and the
    /// settings take the values of the save, over Godot's defaults. A player with no save yet gets the defaults.
    /// When the saves are not ready, or the save cannot be read, the store binds no player:
    /// the settings are the defaults, and no change of them overwrites a save that the game could not read.
    /// </para>
    /// <para>
    /// The store writes only while the saves of that player are still ready. After a sign-out, or while the game is
    /// suspended, <see cref="Save"/> writes nothing and ends with Stale, so the settings of one player never reach the
    /// saves of another. The next <see cref="Load"/> binds the store again. A write that fails raises
    /// <see cref="WriteFailed"/> with its player, so the game can say so, and the changes stay in the settings.
    /// </para>
    /// <para>
    /// Godot writes the settings when the player leaves the options and after each choice of the lobby,
    /// and it commits them at a suspend, at the start of a sign-out and before the quit.
    /// <see cref="Commit"/> is that commit: it writes only settings that changed since the last save.
    /// </para>
    /// <para>
    /// <b>The cloud copy.</b> The settings can keep a copy in an online service (<see cref="ICloudCopiedSave"/>).
    /// Each write that works raises <see cref="Written"/> with its payload, and the copy gets that payload as it is.
    /// The settings take the copy in only when the player has no settings of their own on this device:
    /// no save of them loaded, none was written since the load, and no change waits. Then they take its values,
    /// over Godot's defaults and in each value's range, and write them to the player's saves. Otherwise the
    /// player's own settings win, and the copy gets them. MonoGame NetRumble lets the copy win at each sign-in.
    /// </para>
    /// <para>Use the store on the main thread only, as the save service's rules say.</para>
    /// </remarks>
    public sealed class SettingsStore : ICloudCopiedSave
    {
        private readonly Func<PlatformUser, bool> _hasReadySaves;
        private const float PreviousDefaultMusicVolume = 0.7f;
        private PlatformUser? _player;
        private IGameSaveService? _saves;

        // The last load found the player's settings in the save, or a write of them worked since that load.
        private bool _loadedSaved;
        private bool _savedSinceLoad;
        private bool _migrationMarkerReady;
        private bool _migrationMarkerAttempted;
        private bool _musicDefaultMigrationPending;
        private float _musicDefaultBeforeMigration;

        /// <param name="settings">The settings that the game applies. The store loads into them and saves them.</param>
        /// <param name="hasReadySaves">True while the saves of a player are ready,
        /// so that a write reaches that player's saves.</param>
        public SettingsStore(PlayerSettings settings, Func<PlatformUser, bool> hasReadySaves)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _hasReadySaves = hasReadySaves ?? throw new ArgumentNullException(nameof(hasReadySaves));
        }

        /// <summary>
        /// A write of the settings to the saves of this player failed. The changes stay in the settings.
        /// </summary>
        public event Action<PlatformUser>? WriteFailed;

        public event Action<float, float>? MusicDefaultMigrated;

        /// <inheritdoc />
        /// <remarks>The payload is the settings as the save holds them now.</remarks>
        public event Action<PlatformUser, ReadOnlyMemory<byte>>? Written;

        /// <inheritdoc />
        public SaveFile File => SaveFile.Profile;

        /// <summary>The settings that the game applies.</summary>
        public PlayerSettings Settings { get; }

        /// <summary>
        /// True when the store is bound to a player whose saves are ready, so a change of the settings can be saved.
        /// </summary>
        public bool CanSave => _player is { } player && _saves is not null && _hasReadySaves(player);

        /// <summary>True when the store is bound to <paramref name="player"/>.</summary>
        public bool IsFor(PlatformUser player) => player is not null && ReferenceEquals(_player, player);

        /// <summary>
        /// Loads the settings of <paramref name="player"/> from the player's ready <paramref name="saves"/>,
        /// and binds the store to both. The settings start from the defaults, so nothing of an earlier player stays.
        /// </summary>
        /// <param name="saves">The player's saves, or null when they are not ready.</param>
        public SettingsLoad Load(PlatformUser player, IGameSaveService? saves)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            _player = null;
            _saves = null;
            _loadedSaved = false;
            _savedSinceLoad = false;
            _migrationMarkerReady = false;
            _migrationMarkerAttempted = false;
            _musicDefaultMigrationPending = false;

            if (saves is null)
            {
                Settings.TakeSaved(new PlayerSettings());
                return SettingsLoad.NotRead;
            }

            var read = saves.Read(SaveFile.Profile);

            if (read.Status != SaveStatus.Ok && read.Status != SaveStatus.Missing)
            {
                Settings.TakeSaved(new PlayerSettings());
                return SettingsLoad.NotRead;
            }

            _player = player;
            _saves = saves;
            var migration = saves.Read(SaveFile.ProfileMigration);
            _migrationMarkerReady =
                migration.Status == SaveStatus.Ok && ProfileMigrationPayload.IsComplete(migration.Payload.Span);
            _migrationMarkerAttempted = _migrationMarkerReady;
            var migrationAbsent = !_migrationMarkerReady;

            if (read.Status == SaveStatus.Missing)
            {
                Settings.TakeSaved(new PlayerSettings());
                if (migrationAbsent)
                {
                    TryWriteMigrationMarker();
                }

                return SettingsLoad.Defaults;
            }

            if (ProfilePayload.Read(read.Payload.Span) is { } loaded)
            {
                if (migrationAbsent && loaded.MusicVolume == PreviousDefaultMusicVolume)
                {
                    _musicDefaultBeforeMigration = loaded.MusicVolume;
                    loaded.SetMusicVolume(ProfileDefaults.DefaultMusicVolume);
                    _musicDefaultMigrationPending = true;
                }

                Settings.TakeSaved(loaded);
                _loadedSaved = true;

                if (_musicDefaultMigrationPending)
                {
                    Save();
                }
                else if (migrationAbsent)
                {
                    TryWriteMigrationMarker();
                }

                return SettingsLoad.Loaded;
            }

            Settings.TakeSaved(new PlayerSettings());
            return SettingsLoad.Unreadable;
        }

        /// <summary>Writes the settings now, also when they did not change.</summary>
        /// <returns>Ok; Failed; or Stale when the store is bound to no player whose saves are ready.</returns>
        public SaveStatus Save()
        {
            if (!CanSave || _saves is null || _player is not { } player)
            {
                return SaveStatus.Stale;
            }

            if (_musicDefaultMigrationPending && Settings.MusicVolume != ProfileDefaults.DefaultMusicVolume)
            {
                _musicDefaultMigrationPending = false;
            }

            var status = WriteProfile(player);

            if (status == SaveStatus.Ok)
            {
                if (_musicDefaultMigrationPending)
                {
                    _musicDefaultMigrationPending = false;
                    MusicDefaultMigrated?.Invoke(_musicDefaultBeforeMigration, Settings.MusicVolume);
                }

                if (!_migrationMarkerReady && !_migrationMarkerAttempted)
                {
                    TryWriteMigrationMarker();
                }
            }

            return status;
        }

        private SaveStatus WriteProfile(PlatformUser player)
        {
            var payload = ProfilePayload.Write(Settings);
            var status = _saves!.Write(SaveFile.Profile, payload).Status;

            if (status == SaveStatus.Ok)
            {
                Settings.MarkSaved();
                _savedSinceLoad = true;
                Written?.Invoke(player, payload);
            }
            else if (status == SaveStatus.Failed)
            {
                WriteFailed?.Invoke(player);
            }

            return status;
        }

        private void TryWriteMigrationMarker()
        {
            if (_migrationMarkerReady || _migrationMarkerAttempted)
            {
                return;
            }

            _migrationMarkerAttempted = true;

            if (!CanSave || _saves is null)
            {
                Debug.LogWarning($"NetRumble settings: music migration marker write failed status={SaveStatus.Stale}.");
                return;
            }

            var status = _saves.Write(SaveFile.ProfileMigration, ProfileMigrationPayload.Write()).Status;
            _migrationMarkerReady = status == SaveStatus.Ok;

            if (!_migrationMarkerReady)
            {
                Debug.LogWarning($"NetRumble settings: music migration marker write failed status={status}.");
            }
        }

        /// <summary>Writes the settings when they changed since the last save.</summary>
        public SettingsCommit Commit()
        {
            if (!Settings.HasUnsavedChanges)
            {
                return SettingsCommit.NothingWaited;
            }

            return Save() switch
            {
                SaveStatus.Ok => SettingsCommit.Written,
                SaveStatus.Stale => SettingsCommit.NotReady,
                _ => SettingsCommit.Failed,
            };
        }

        /// <inheritdoc />
        /// <remarks>
        /// True while the store is bound to <paramref name="player"/>, whose saves are ready, so a write reaches them.
        /// </remarks>
        public bool IsReadyFor(PlatformUser player) => IsFor(player) && CanSave;

        /// <inheritdoc />
        /// <remarks>
        /// The copy keeps the settings as they are. A payload that is larger than the copy holds stays larger:
        /// the online service refuses it, and the settings stay only in the player's saves.
        /// </remarks>
        public byte[] CloudCopyOf(ReadOnlySpan<byte> payload, int maxBytes) => payload.ToArray();

        /// <inheritdoc />
        /// <remarks>
        /// When the player has settings of their own on this device, they win:
        /// the answer is <see cref="CloudCopyOutcome.Kept"/> with them as the upload,
        /// or <see cref="CloudCopyOutcome.Same"/> when the copy holds them already.
        /// A change that still waits goes to the copy with its own write. Otherwise the settings take the values
        /// of the copy and write them (<see cref="CloudCopyOutcome.Taken"/>), so the game applies them at once.
        /// </remarks>
        public CloudCopyAnswer TakeCloudCopy(PlatformUser player, ReadOnlySpan<byte> cloudPayload, int maxBytes)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (!IsReadyFor(player))
            {
                return CloudCopyAnswer.Of(CloudCopyOutcome.NotReady);
            }

            if (HasOwnSettings)
            {
                if (Settings.HasUnsavedChanges)
                {
                    return CloudCopyAnswer.Of(CloudCopyOutcome.Kept);
                }

                var own = ProfilePayload.Write(Settings);
                return own.AsSpan().SequenceEqual(cloudPayload)
                    ? CloudCopyAnswer.Of(CloudCopyOutcome.Same)
                    : CloudCopyAnswer.Of(CloudCopyOutcome.Kept, own);
            }

            if (cloudPayload.IsEmpty)
            {
                return CloudCopyAnswer.Of(CloudCopyOutcome.Same);
            }

            if (ProfilePayload.Read(cloudPayload) is not { } copy)
            {
                return CloudCopyAnswer.Of(CloudCopyOutcome.Unreadable);
            }

            Settings.TakeSaved(copy);

            return Save() switch
            {
                SaveStatus.Ok => CloudCopyAnswer.Of(CloudCopyOutcome.Taken),
                SaveStatus.Stale => CloudCopyAnswer.Of(CloudCopyOutcome.NotReady),
                _ => CloudCopyAnswer.Of(CloudCopyOutcome.WriteFailed),
            };
        }

        // True when the player has settings of their own on this device:
        // a save of them loaded, a write of them worked since, or a change waits.
        private bool HasOwnSettings => _loadedSaved || _savedSinceLoad || Settings.HasUnsavedChanges;
    }
}
