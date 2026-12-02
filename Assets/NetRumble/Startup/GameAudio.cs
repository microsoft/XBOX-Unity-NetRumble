// The game's audio at the platform's events: muted while constrained, paused from suspend to resume, and before quit.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game at ff49202 (MIT):
// Lifecycle/LifecycleCoordinator.cs (175, 256, 428) and NetRumbleGame.cs (585).
// Godot NetRumble mutes and stops its audio in main.gd and audio_manager.gd.
#nullable enable

using NetRumble.Game.Audio;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// The game's audio at the platform's events. While the game is constrained, the audio is
    /// muted, and the sounds and the music go on in silence. At a suspend, every sound and the
    /// music stop, and the audio pauses until the resume. The resume starts the music again
    /// from the beginning, with no other sound. Before the game quits, every sound stops, and
    /// the audio stays paused.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The mute is the platform's, apart from a volume that the player sets: it puts back the
    /// volume that it found, so the player's own volume stays as it was.
    /// </para>
    /// <para>
    /// MonoGame starts the music again at a resume, and does not only unmute it
    /// (LifecycleCoordinator.cs:256). At the end, <see cref="Reset"/> puts the audio back as it
    /// found it, so a later Play Mode session in the Editor does not start muted or paused.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class GameAudio
    {
        private bool _muted;
        private float _volumeBeforeMute = 1f;
        private bool _suspended;
        private bool _quitting;

        /// <summary>Mutes the audio while the game is constrained, and puts the volume back after.</summary>
        public void SetConstrained(bool constrained)
        {
            if (constrained == _muted)
            {
                return;
            }

            _muted = constrained;

            if (constrained)
            {
                _volumeBeforeMute = AudioListener.volume;
                AudioListener.volume = 0f;
            }
            else
            {
                AudioListener.volume = _volumeBeforeMute;
            }
        }

        /// <summary>Stops every sound, and pauses the audio until the resume.</summary>
        public SuspendStepResult Suspend()
        {
            StopAllSounds();
            _suspended = true;
            AudioListener.pause = true;
            return SuspendStepResult.Done("every sound stopped, and the audio pauses until the resume");
        }

        /// <summary>
        /// Starts the audio again after a resume, with the music from the beginning and no other sound from before.
        /// </summary>
        public void Resume()
        {
            // A sound that the game started while it was suspended
            // waits in the pause, so it stops before the audio goes on.
            StopAllSounds();
            _suspended = false;
            AudioListener.pause = _quitting;

            if (_quitting)
            {
                return;
            }

            var music = Object.FindAnyObjectByType<GameMusic>();

            if (music != null)
            {
                music.Play();
            }
        }

        /// <summary>Stops every sound before the game quits, and keeps the audio paused until the end.</summary>
        public void StopForQuit()
        {
            StopAllSounds();
            _quitting = true;
            AudioListener.pause = true;
        }

        /// <summary>Puts the audio back as it found it, at the end of the game.</summary>
        public void Reset()
        {
            SetConstrained(false);

            if (_suspended || _quitting)
            {
                _suspended = false;
                _quitting = false;
                AudioListener.pause = false;
            }
        }

        private static void StopAllSounds()
        {
            foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                source.Stop();
            }
        }
    }
}
