// Where the sound effects report how often each sound played, so that a development run can show it.
#nullable enable

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// Where the sound effects report how often each sound played, so that a log reader can check a development run
    /// from its log. A release build reports nowhere (<see cref="NullAudioEvidence"/>).
    /// </summary>
    /// <remarks>
    /// The game layer only counts. It reports at the end of each match and when its voices go, never in a frame.
    /// </remarks>
    public interface IAudioEvidence
    {
        /// <summary>
        /// The sound with the key <paramref name="cue"/>, such as LaserFire,
        /// played <paramref name="played"/> times since the last report.
        /// <paramref name="stolen"/> of those times it took a voice that still played another sound.
        /// </summary>
        void CuePlayed(string cue, int played, int stolen);
    }
}
