// Makes the game's start-up object after the first scene loads, unless the scene has a game or its own start-up.
#nullable enable

using NetRumble.Game.Gameplay;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>Makes the start-up object of the game once, after the first scene loads.</summary>
    /// <remarks>
    /// <para>
    /// Unity runs <see cref="StartWhenSceneHasNoGame"/> after the first scene loads: when Play
    /// starts in the Editor, and when a player starts. So the game needs no scene of its own,
    /// and the empty start scene is enough. This is the only start-up hook of the game.
    /// </para>
    /// <para>
    /// A scene that already holds a <see cref="GameBootstrap"/> or a <see cref="MatchHost"/>
    /// has a game, and a scene that holds an <see cref="OwnStartup"/> starts its own services, so
    /// the hook leaves it alone.
    /// </para>
    /// </remarks>
    internal static class StartupHook
    {
        /// <summary>The name of the start-up object.</summary>
        public const string GameObjectName = "NetRumble";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartWhenSceneHasNoGame()
        {
            if (Object.FindAnyObjectByType<GameBootstrap>(FindObjectsInactive.Include) != null
                || Object.FindAnyObjectByType<MatchHost>(FindObjectsInactive.Include) != null
                || Object.FindAnyObjectByType<OwnStartup>(FindObjectsInactive.Include) != null)
            {
                return;
            }

            var game = new GameObject(GameObjectName);
            Object.DontDestroyOnLoad(game);
            game.AddComponent<GameBootstrap>();
        }
    }
}
