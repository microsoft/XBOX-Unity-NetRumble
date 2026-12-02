using System;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Adds the PlayFab adapter's step to Unity's player loop, and removes it. The step is the first system of
    // the EarlyUpdate stage. Netcode for GameObjects 2.13.3 reads its transport later in that stage:
    // its NetworkEarlyUpdate system goes before EarlyUpdate.ScriptRunDelayedStartupFrame
    // (Runtime/Core/NetworkUpdateLoop.cs, line 414), and there NetworkManager polls the transport and
    // handles the received messages (Runtime/Core/NetworkManager.cs, lines 351-364). So the Party pump runs
    // before Netcode reads data, whichever of the two adds its system first. Use it on the main thread only.
    internal static class PlayerLoopStep
    {
        // Adds the step. It fails with AlreadyExists when a PlayFab
        // adapter step is in the loop, so the step can never run twice.
        internal static KitResult Insert(PlayerLoopSystem.UpdateFunction update)
        {
            PlayerLoopSystem root = PlayerLoop.GetCurrentPlayerLoop();
            int stageIndex = IndexOfStage(root);
            if (stageIndex < 0)
            {
                return KitResult.Failure(KitErrorCode.InternalError);
            }

            PlayerLoopSystem[] systems =
                root.subSystemList[stageIndex].subSystemList ?? Array.Empty<PlayerLoopSystem>();
            if (CountSteps(systems, null) != 0)
            {
                return KitResult.Failure(KitErrorCode.AlreadyExists);
            }

            var withStep = new PlayerLoopSystem[systems.Length + 1];
            withStep[0] = new PlayerLoopSystem { type = typeof(PlayFabAdapterStep), updateDelegate = update };
            Array.Copy(systems, 0, withStep, 1, systems.Length);
            root.subSystemList[stageIndex].subSystemList = withStep;
            PlayerLoop.SetPlayerLoop(root);
            return KitResult.Success;
        }

        // Removes the step of one runtime: the step that runs this delegate.
        // Unity applies the change from the next frame on (Unity 6000.3 manual,
        // PlayerLoop.SetPlayerLoop), so a runtime may remove its step while that step runs.
        internal static void Remove(PlayerLoopSystem.UpdateFunction update)
        {
            RemoveSteps(update);
        }

        // Removes every PlayFab adapter step, also one that an earlier Play Mode session left behind.
        internal static void RemoveAll()
        {
            RemoveSteps(null);
        }

        // only: the delegate of the step to remove, or null for every PlayFab adapter step.
        private static void RemoveSteps(PlayerLoopSystem.UpdateFunction only)
        {
            PlayerLoopSystem root = PlayerLoop.GetCurrentPlayerLoop();
            int stageIndex = IndexOfStage(root);
            if (stageIndex < 0)
            {
                return;
            }

            PlayerLoopSystem[] systems = root.subSystemList[stageIndex].subSystemList;
            int stepCount = systems == null ? 0 : CountSteps(systems, only);
            if (stepCount == 0)
            {
                return;
            }

            var withoutSteps = new PlayerLoopSystem[systems.Length - stepCount];
            int kept = 0;
            for (int index = 0; index < systems.Length; index++)
            {
                if (!IsStep(systems[index], only))
                {
                    withoutSteps[kept] = systems[index];
                    kept++;
                }
            }

            root.subSystemList[stageIndex].subSystemList = withoutSteps;
            PlayerLoop.SetPlayerLoop(root);
        }

        private static int IndexOfStage(PlayerLoopSystem root)
        {
            PlayerLoopSystem[] stages = root.subSystemList;
            if (stages == null)
            {
                return -1;
            }

            for (int index = 0; index < stages.Length; index++)
            {
                if (stages[index].type == typeof(EarlyUpdate))
                {
                    return index;
                }
            }

            return -1;
        }

        private static int CountSteps(PlayerLoopSystem[] systems, PlayerLoopSystem.UpdateFunction only)
        {
            int count = 0;
            for (int index = 0; index < systems.Length; index++)
            {
                if (IsStep(systems[index], only))
                {
                    count++;
                }
            }

            return count;
        }

        // only: the delegate of the step, or null for any PlayFab adapter step.
        private static bool IsStep(PlayerLoopSystem system, PlayerLoopSystem.UpdateFunction only) =>
            system.type == typeof(PlayFabAdapterStep) && (only == null || system.updateDelegate == only);

        // Names the PlayFab adapter's system in the player loop and in the Unity Profiler.
        private struct PlayFabAdapterStep
        {
        }
    }
}
