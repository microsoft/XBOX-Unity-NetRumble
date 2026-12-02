#nullable enable

using UnityEngine;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// Drives one <see cref="MatchSession"/> each frame, and ends it with the host.
    /// </summary>
    /// <remarks>
    /// It is the only part of the match that reads Unity's clock. A scene with a match host
    /// already has a game, so the development start-up of Practice leaves such a scene alone.
    /// </remarks>
    public sealed class MatchHost : MonoBehaviour
    {
        private MatchSession? _session;

        /// <summary>The running match, or null.</summary>
        public MatchSession? Session => _session;

        /// <summary>Ends the running match, if any, and drives <paramref name="session"/> from now on.</summary>
        public void Run(MatchSession session)
        {
            Stop();
            _session = session;
        }

        /// <summary>Ends the running match, if any.</summary>
        public void Stop()
        {
            var session = _session;
            _session = null;
            session?.Dispose();
        }

        private void Update() => _session?.Update(Time.deltaTime, Time.unscaledTime);

        private void OnDestroy() => Stop();
    }
}
