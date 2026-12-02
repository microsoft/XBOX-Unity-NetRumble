// Marks a scene that starts its own services, so the game does not start in it.
#nullable enable

using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// Marks a scene that starts its own services. The game's start-up hook leaves a scene with this
    /// component alone, so the game does not start in it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OwnStartup : MonoBehaviour
    {
    }
}
