// The SDK task queues of the sign-in, and the receivers that give each ended call to the sign-in.

using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    public sealed partial class PlayerSignIn
    {
        // The SDK task queues of the sign-in. Create makes them before the sign-in. When a later step of Create fails,
        // the queues that it made stay with the runtime, empty.
        private readonly struct SignInTasks
        {
            private SignInTasks(
                int capacity,
                SdkTaskQueue<PF.PFResult<PF.PFPlayerEntity>> signIns,
                SdkTaskQueue<PF.PFResult> refreshes,
                SdkTaskQueue<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>> displayNames,
                SdkTaskQueue<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>> ownerChecks)
            {
                Capacity = capacity;
                SignIns = signIns;
                Refreshes = refreshes;
                DisplayNames = displayNames;
                OwnerChecks = ownerChecks;
            }

            internal int Capacity { get; }

            internal SdkTaskQueue<PF.PFResult<PF.PFPlayerEntity>> SignIns { get; }

            internal SdkTaskQueue<PF.PFResult> Refreshes { get; }

            internal SdkTaskQueue<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>> DisplayNames { get; }

            internal SdkTaskQueue<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>>
                OwnerChecks { get; }

            // capacity: the most calls of each kind that can run at once.
            internal static KitResult Create(SdkTaskCollector collector, int capacity, out SignInTasks tasks)
            {
                tasks = default;
                KitResult made =
                    collector.CreateQueue(capacity, out SdkTaskQueue<PF.PFResult<PF.PFPlayerEntity>> signIns);
                if (made.Failed)
                {
                    return made;
                }

                made = collector.CreateQueue(capacity, out SdkTaskQueue<PF.PFResult> refreshes);
                if (made.Failed)
                {
                    return made;
                }

                made = collector.CreateQueue(
                    capacity,
                    out SdkTaskQueue<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>> displayNames);
                if (made.Failed)
                {
                    return made;
                }

                made = collector.CreateQueue(
                    capacity,
                    out SdkTaskQueue<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>>
                        ownerChecks);
                if (made.Failed)
                {
                    return made;
                }

                tasks = new SignInTasks(capacity, signIns, refreshes, displayNames, ownerChecks);
                return KitResult.Success;
            }
        }

        // Gives the answer of each ended sign-in call to the sign-in, during its pump step.
        private sealed class SignInReceiver : ISdkTaskReceiver<PF.PFResult<PF.PFPlayerEntity>>
        {
            private readonly PlayerSignIn _owner;

            internal SignInReceiver(PlayerSignIn owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(
                OperationHandle operation,
                PF.PFResult<PF.PFPlayerEntity> result,
                KitResult failure) =>
                _owner.OnSignInEnded(operation, result, failure);
        }

        // Gives the answer of each ended refresh call to the sign-in, during its pump step.
        private sealed class RefreshReceiver : ISdkTaskReceiver<PF.PFResult>
        {
            private readonly PlayerSignIn _owner;

            internal RefreshReceiver(PlayerSignIn owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(OperationHandle operation, PF.PFResult result, KitResult failure) =>
                _owner.OnRefreshEnded(operation, result, failure);
        }

        // Gives the answer of each ended change of the display name to the sign-in, during its pump step.
        private sealed class DisplayNameReceiver
            : ISdkTaskReceiver<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>>
        {
            private readonly PlayerSignIn _owner;

            internal DisplayNameReceiver(PlayerSignIn owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(
                OperationHandle operation,
                PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse> result,
                KitResult failure) =>
                _owner.OnDisplayNameEnded(operation, result, failure);
        }

        // Gives each sign-in answer that the queue drops after the forced shutdown to the sign-in,
        // which closes its entity. The queue calls it in ForceShutdown and in the
        // runtime's step that reads SDK tasks, before PlayFab services close.
        private sealed class LateEntityCloser : ISdkTaskCleanup<PF.PFResult<PF.PFPlayerEntity>>
        {
            private readonly PlayerSignIn _owner;

            internal LateEntityCloser(PlayerSignIn owner)
            {
                _owner = owner;
            }

            public void CleanUp(PF.PFResult<PF.PFPlayerEntity> result) => _owner.CloseLateEntity(result);
        }
    }
}
