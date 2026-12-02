namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The status of the one Xbox privacy check that can run at a time.
    internal enum PrivacyCheckStatus
    {
        // No check runs, and no answer waits. A check can start.
        Idle = 0,

        // A check runs, or a dropped check still waits for its answers.
        Running = 1,

        // The answers wait to be read.
        Finished = 2,
    }
}
