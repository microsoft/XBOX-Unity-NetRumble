#nullable enable

using System;

namespace NetRumble.Adapters.PlayFab
{
    internal interface ISavesRequestHold
    {
        bool Hold(TimeSpan now);

        SavesRequestHoldState Check(TimeSpan now);

        void RequestStarted();

        void Clear();
    }

    internal enum SavesRequestHoldState
    {
        Waiting = 0,
        Released = 1,
        TimedOut = 2,
    }
}