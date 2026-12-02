// Writes the lines of Unity's audio output: one at the start, and one at each change, such as a headset plugged in.
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the lines of Unity's audio output: the line at the start, and one line each time Unity reports a change
    /// of its output, so that a log reader can judge a change of a headset, with no person who listens.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unity raises <see cref="AudioSettings.OnAudioConfigurationChanged"/> when the system's default output device
    /// changes, such as when a USB headset is plugged in or taken out, and when the settings of the output change
    /// with no change of the device, such as its sample rate in the system's sound settings. The line of a change
    /// says which of the two it was, and gives the sample rate and the speaker mode of the output that Unity uses
    /// after the change. Every build writes it, also a release build, and only at Unity's event, never in a frame.
    /// Development builds and the Editor also write the line at the start, through <c>AudioOutcomes</c>.
    /// </para>
    /// <para>
    /// No line names a device, because the name that the system gives a device can hold a person's name.
    /// </para>
    /// <para>
    /// Make one at the start and dispose it at the end, on the main thread,
    /// so that a later Play Mode session in the Editor writes no line for this one.
    /// </para>
    /// </remarks>
    internal sealed class AudioOutputOutcomes : IDisposable
    {
        /// <summary>The area of the audio lines.</summary>
        internal const string Area = "audio";

        /// <summary>Starts to write a line at each change of Unity's audio output.</summary>
        public AudioOutputOutcomes() => AudioSettings.OnAudioConfigurationChanged += OnConfigurationChanged;

        /// <summary>Stops the lines of the changes.</summary>
        public void Dispose() => AudioSettings.OnAudioConfigurationChanged -= OnConfigurationChanged;

        /// <summary>
        /// Writes the line of Unity's audio output at the start, with how many sounds can play at once.
        /// </summary>
        internal static void WriteStart(int voices) => Write("output", "ready", OutcomeFact.Count("voices", voices));

        // Unity gives a rate of 0 when its audio does not run, and then no sound can play.
        private static void Write(string step, string whileRunning, OutcomeFact last)
        {
            var rate = AudioSettings.outputSampleRate;
            OutcomeLog.Write(
                Area,
                step,
                rate > 0 ? whileRunning : "missing",
                OutcomeFact.Count("rate", rate),
                OutcomeFact.Name("speakers", AudioSettings.speakerMode.ToString()),
                last);
        }

        private void OnConfigurationChanged(bool deviceWasChanged)
            => Write("route", "changed", OutcomeFact.Word("cause", deviceWasChanged ? "device" : "configuration"));
    }
}
