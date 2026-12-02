// The one owner of the sounds of the menus, and of the music that plays from the boot.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game at ff49202 (MIT):
// UI/Widgets/Button.cs (46-52, 61-64), UI/Widgets/Spinner.cs (86, 167),
// UI/Screen.cs (84-97), Content/AssetRegistry.cs (117-118, 186) and NetRumbleGame.cs (251).
#nullable enable

using System;
using NetRumble.Game.Audio;
using NetRumble.Game.Content;
using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>Plays the menu sounds of every screen through the effects level, and starts the music.</summary>
    /// <remarks>
    /// <para>
    /// MonoGame has two menu sounds. Menu_Scroll plays when the focus moves to a control
    /// (Button.cs:46-52, Spinner.cs:86). Menu_Select plays when a control runs its command
    /// (Button.cs:61-64). Back and the error dialogs play no sound (Screen.cs:84-97).
    /// </para>
    /// <para>
    /// The menu sounds follow the master and effects levels. The music starts here because the
    /// menus are the first thing that the boot makes with the audio mix (NetRumbleGame.cs:251),
    /// and it goes with the menus at the end.
    /// </para>
    /// </remarks>
    public sealed class MenuAudio : IDisposable
    {
        private readonly AudioMix _mix;
        private readonly GameObject _host;
        private readonly AudioSource _source;
        private readonly AudioClip _scroll;
        private readonly AudioClip _select;
        private bool _disposed;

        /// <param name="parent">The UI root that owns the audio sources.</param>
        /// <param name="mix">The game's audio levels.</param>
        public MenuAudio(Transform parent, AudioMix mix)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            _mix = mix ?? throw new ArgumentNullException(nameof(mix));
            _scroll = GameContent.LoadMenuScroll();
            _select = GameContent.LoadMenuSelect();
            var music = GameContent.LoadMusic();

            _host = new GameObject("Menu Audio");
            _host.transform.SetParent(parent, false);
            _source = _host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;

            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
            {
                _host.AddComponent<AudioListener>();
            }

            GameMusic.Create(_host.transform, _mix, music);
            _mix.Changed += ApplyGain;
            ApplyGain();
        }

        /// <summary>Plays Menu_Scroll when the focus moves to another control on the same screen.</summary>
        public void Navigate() => Play(_scroll);

        /// <summary>Plays Menu_Select when a control runs its command.</summary>
        public void Confirm() => Play(_select);

        /// <summary>Plays no sound: MonoGame's Back is silent (Screen.cs:84-86, 97).</summary>
        public void Cancel()
        {
        }

        /// <summary>Plays no sound: MonoGame opens its error dialogs in silence.</summary>
        public void Error()
        {
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _mix.Changed -= ApplyGain;

            if (_host != null)
            {
                UnityEngine.Object.Destroy(_host);
            }
        }

        private void Play(AudioClip clip)
        {
            if (!_disposed && _source != null)
            {
                _source.PlayOneShot(clip);
            }
        }

        private void ApplyGain()
        {
            if (_source != null)
            {
                _source.volume = _mix.Gain(AudioBus.Effects);
            }
        }
    }
}
