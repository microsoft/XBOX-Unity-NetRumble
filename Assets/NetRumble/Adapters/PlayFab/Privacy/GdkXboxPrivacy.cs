using System;
using System.Threading;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using Unity.XGamingRuntime;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The Xbox privacy checks of Party chat through Unity's GDK package:
    // SDK.XBL.XblPrivacyGetMuteListAsync, XblPrivacyGetAvoidListAsync and XblPrivacyBatchCheckPermissionAsync
    // (com.unity.microsoft.gdk 1.7.0, Runtime/XBL/Privacy/XblPrivacy.cs, lines 46, 15 and 181).
    // The GDK completes each call on the thread that dispatches its task queue, so a lock guards the answers.
    // Each list reply that succeeds stays for the session, also when the rest of its check fails or is dropped.
    // Only the end of the session, or ForgetLists after the account of the local player changed, drops a list reply.
    // The GDK gives no way to cancel these calls: each wrapper keeps its XAsyncBlock to itself (XblPrivacy.cs,
    // lines 23, 54 and 194), and XAsyncCancel needs that block (Runtime/XAsyncBlock.cs, line 169).
    // So the object counts the calls that can still call back, and each callback counts itself down as its last step.
    // The Party owner reports that it is shut down only when the count is zero (IKitSubsystem.IsShutDown).
    // Each GDK call runs inside its own profiler marker, so a measurement shows the garbage of the GDK package apart.
    internal sealed class GdkXboxPrivacy : IXboxPrivacy
    {
        private const int CallsPerCheck = 3;

        // E_UNEXPECTED: the batch check reported success without answers.
        private const int MissingAnswers = unchecked((int)0x8000FFFF);

        // E_FAIL: a call threw before the GDK took it, and its exception has no failure code.
        private const int CallFailed = unchecked((int)0x80004005);

        private static readonly ProfilerMarker XUserGetIdMarker = new ProfilerMarker("PlayFabAdapter.Gdk.XUserGetId");
        private static readonly ProfilerMarker CreateContextMarker =
            new ProfilerMarker("PlayFabAdapter.Gdk.XblContextCreateHandle");
        private static readonly ProfilerMarker CloseContextMarker =
            new ProfilerMarker("PlayFabAdapter.Gdk.XblContextCloseHandle");
        private static readonly ProfilerMarker MuteListMarker =
            new ProfilerMarker("PlayFabAdapter.Gdk.XblPrivacyGetMuteListAsync");
        private static readonly ProfilerMarker AvoidListMarker =
            new ProfilerMarker("PlayFabAdapter.Gdk.XblPrivacyGetAvoidListAsync");
        private static readonly ProfilerMarker BatchCheckMarker =
            new ProfilerMarker("PlayFabAdapter.Gdk.XblPrivacyBatchCheckPermissionAsync");

        private readonly object _sync = new object();
        private readonly XblPermission[] _permissions;

        // The batch call reads an array of exactly the targets, so each count has its own reused array.
        private readonly ulong[][] _targetsByCount;

        // The completion delegates exist once, so a call allocates none in the PlayFab adapter's code.
        private readonly XblPrivacyGetMuteListCompleted _muteListRead;
        private readonly XblPrivacyGetAvoidListCompleted _avoidListRead;
        private readonly XblPrivacyBatchCheckPermissionCompleted _permissionsChecked;

        // Used on the main thread only.
        private XblContextHandle _context;

        // The GDK calls that can still call back. Changed with Interlocked only.
        private int _callsInFlight;

        // Guarded by _sync.
        private PrivacyCheckStatus _status;
        private bool _dropAnswers;
        private bool _dropLists;
        private int _pendingCalls;
        private int _failure;
        private XblPermissionCheckResult[] _answers;

        // The newest list replies of the session that succeeded. Guarded by _sync.
        private ulong[] _muteList;
        private ulong[] _avoidList;
        private bool _hasMuteList;
        private bool _hasAvoidList;
        private int _listsVersion;

        // Allocates the arrays and the delegates here, at setup.
        internal GdkXboxPrivacy(int capacity)
        {
            _permissions = new[] { XblPermission.CommunicateUsingVoice, XblPermission.CommunicateUsingText };
            _targetsByCount = new ulong[capacity + 1][];
            for (int count = 1; count <= capacity; count++)
            {
                _targetsByCount[count] = new ulong[count];
            }

            _muteListRead = OnMuteListRead;
            _avoidListRead = OnAvoidListRead;
            _permissionsChecked = OnPermissionsChecked;
        }

        public PrivacyCheckStatus Status
        {
            [HotPath]
            get
            {
                lock (_sync)
                {
                    return _status;
                }
            }
        }

        public KitResult CheckResult
        {
            [HotPath]
            get
            {
                lock (_sync)
                {
                    return _failure == 0 ? KitResult.Success : KitResult.Failure(KitErrorCode.SdkError, _failure, true);
                }
            }
        }

        public int ListsVersion
        {
            [HotPath]
            get
            {
                lock (_sync)
                {
                    return _listsVersion;
                }
            }
        }

        public bool HasPendingCallbacks
        {
            [HotPath]
            get => Volatile.Read(ref _callsInFlight) != 0;
        }

        [HotPath]
        public KitResult Open(XUserHandle user, out XboxUserId localXboxUserId)
        {
            localXboxUserId = default;
            if (_context is not null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            if (user is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            int hresult;
            ulong xuid;
            XUserGetIdMarker.Begin();
            try
            {
                hresult = SDK.XUserGetId(user, out xuid);
            }
            finally
            {
                XUserGetIdMarker.End();
            }

            if (hresult < 0)
            {
                return KitResult.Failure(KitErrorCode.SdkError, hresult, false);
            }

            KitResult valid = XboxUserId.FromValue(xuid, out XboxUserId xboxUserId);
            if (valid.Failed)
            {
                return valid;
            }

            XblContextHandle context;
            CreateContextMarker.Begin();
            try
            {
                hresult = SDK.XBL.XblContextCreateHandle(user, out context);
            }
            finally
            {
                CreateContextMarker.End();
            }

            if (hresult < 0)
            {
                return KitResult.Failure(KitErrorCode.SdkError, hresult, false);
            }

            _context = context;
            localXboxUserId = xboxUserId;
            return KitResult.Success;
        }

        [HotPath]
        public void Close()
        {
            lock (_sync)
            {
                if (_status == PrivacyCheckStatus.Running)
                {
                    _dropAnswers = true;
                    _dropLists = true;
                }
                else if (_status == PrivacyCheckStatus.Finished)
                {
                    ClearAnswers();
                    _status = PrivacyCheckStatus.Idle;
                }

                ClearLists();
            }

            if (_context is null)
            {
                return;
            }

            CloseContextMarker.Begin();
            try
            {
                SDK.XBL.XblContextCloseHandle(_context);
            }
            finally
            {
                CloseContextMarker.End();
            }

            _context = null;
        }

        [HotPath]
        public KitResult StartCheck(ReadOnlySpan<XboxUserId> players)
        {
            if (_context is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            if (players.Length < 1 || players.Length >= _targetsByCount.Length)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            lock (_sync)
            {
                if (_status != PrivacyCheckStatus.Idle)
                {
                    return KitResult.Failure(KitErrorCode.InvalidState);
                }

                _status = PrivacyCheckStatus.Running;
                _dropAnswers = false;
                _dropLists = false;
                _pendingCalls = CallsPerCheck;
                _failure = 0;
            }

            ulong[] targets = _targetsByCount[players.Length];
            for (int index = 0; index < players.Length; index++)
            {
                targets[index] = players[index].Value;
            }

            // A GDK call that cannot start calls its completion at once with the failure, so each call ends
            // exactly once (XblPrivacy.cs, lines 48-52 and 69-74, 17-21 and 38-43, 188-192 and 233-238).
            // A call that throws never reached the native call, so no completion comes for it.
            // Each call counts up before it starts, because its completion can run before the start returns.
            Interlocked.Increment(ref _callsInFlight);
            MuteListMarker.Begin();
            try
            {
                SDK.XBL.XblPrivacyGetMuteListAsync(_context, _muteListRead);
            }
            catch (Exception exception)
            {
                EndCallThatDidNotStart(exception);
            }
            finally
            {
                MuteListMarker.End();
            }

            Interlocked.Increment(ref _callsInFlight);
            AvoidListMarker.Begin();
            try
            {
                SDK.XBL.XblPrivacyGetAvoidListAsync(_context, _avoidListRead);
            }
            catch (Exception exception)
            {
                EndCallThatDidNotStart(exception);
            }
            finally
            {
                AvoidListMarker.End();
            }

            Interlocked.Increment(ref _callsInFlight);
            BatchCheckMarker.Begin();
            try
            {
                SDK.XBL.XblPrivacyBatchCheckPermissionAsync(_context, _permissions, targets, null, _permissionsChecked);
            }
            catch (Exception exception)
            {
                EndCallThatDidNotStart(exception);
            }
            finally
            {
                BatchCheckMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        public bool TryReadPermissions(XboxUserId player, out bool voicePermitted, out bool textPermitted)
        {
            voicePermitted = false;
            textPermitted = false;
            lock (_sync)
            {
                XblPermissionCheckResult[] answers = _answers;
                if (_status != PrivacyCheckStatus.Finished || answers is null)
                {
                    return false;
                }

                ulong target = player.Value;
                for (int index = 0; index < answers.Length; index++)
                {
                    XblPermissionCheckResult answer = answers[index];
                    if (answer is null || answer.TargetXuid != target)
                    {
                        continue;
                    }

                    XblPermission permission = answer.PermissionRequested;
                    if (permission == XblPermission.CommunicateUsingVoice)
                    {
                        voicePermitted = answer.IsAllowed;
                    }
                    else if (permission == XblPermission.CommunicateUsingText)
                    {
                        textPermitted = answer.IsAllowed;
                    }
                }

                return true;
            }
        }

        [HotPath]
        public void ReadListMembership(
            XboxUserId player,
            out XboxListMembership muteList,
            out XboxListMembership avoidList)
        {
            lock (_sync)
            {
                muteList = Membership(_hasMuteList, _muteList, player.Value);
                avoidList = Membership(_hasAvoidList, _avoidList, player.Value);
            }
        }

        [HotPath]
        public void Release()
        {
            lock (_sync)
            {
                if (_status == PrivacyCheckStatus.Finished)
                {
                    ClearAnswers();
                    _status = PrivacyCheckStatus.Idle;
                }
                else if (_status == PrivacyCheckStatus.Running)
                {
                    _dropAnswers = true;
                }
            }
        }

        [HotPath]
        public void ForgetLists()
        {
            lock (_sync)
            {
                if (_status == PrivacyCheckStatus.Running)
                {
                    _dropLists = true;
                }

                ClearLists();
                _listsVersion++;
            }
        }

        private static bool Contains(ulong[] list, ulong value)
        {
            if (list is null)
            {
                return false;
            }

            for (int index = 0; index < list.Length; index++)
            {
                if (list[index] == value)
                {
                    return true;
                }
            }

            return false;
        }

        private static XboxListMembership Membership(bool listRead, ulong[] list, ulong value)
        {
            if (!listRead)
            {
                return XboxListMembership.Unknown;
            }

            return Contains(list, value) ? XboxListMembership.Listed : XboxListMembership.NotListed;
        }

        [HotPath]
        private void OnMuteListRead(int hresult, ulong[] xuids)
        {
            lock (_sync)
            {
                if (_status == PrivacyCheckStatus.Running)
                {
                    if (KeepsList(hresult))
                    {
                        _muteList = xuids;
                        _hasMuteList = true;
                        _listsVersion++;
                    }

                    EndCall(hresult);
                }
            }

            Interlocked.Decrement(ref _callsInFlight);
        }

        [HotPath]
        private void OnAvoidListRead(int hresult, ulong[] xuids)
        {
            lock (_sync)
            {
                if (_status == PrivacyCheckStatus.Running)
                {
                    if (KeepsList(hresult))
                    {
                        _avoidList = xuids;
                        _hasAvoidList = true;
                        _listsVersion++;
                    }

                    EndCall(hresult);
                }
            }

            Interlocked.Decrement(ref _callsInFlight);
        }

        [HotPath]
        private void OnPermissionsChecked(int hresult, XblPermissionCheckResult[] answers)
        {
            lock (_sync)
            {
                if (_status == PrivacyCheckStatus.Running)
                {
                    // Only a successful reply keeps its answers,
                    // so that TryReadPermissions can tell a failed call from a denial.
                    int result = hresult >= 0 && answers is null ? MissingAnswers : hresult;
                    _answers = result >= 0 ? answers : null;
                    EndCall(result);
                }
            }

            Interlocked.Decrement(ref _callsInFlight);
        }

        // The GDK did not take the call, so no completion comes: the check ends the call as a failure here.
        private void EndCallThatDidNotStart(Exception exception)
        {
            lock (_sync)
            {
                EndCall(exception.HResult < 0 ? exception.HResult : CallFailed);
            }

            Interlocked.Decrement(ref _callsInFlight);
        }

        // Runs inside the lock. A list reply that succeeded counts until
        // the session ends, also after a time limit dropped its check.
        private bool KeepsList(int hresult) => hresult >= 0 && !_dropLists;

        // Runs inside the lock.
        private void EndCall(int hresult)
        {
            if (hresult < 0 && _failure == 0)
            {
                _failure = hresult;
            }

            _pendingCalls--;
            if (_pendingCalls > 0)
            {
                return;
            }

            if (_dropAnswers)
            {
                ClearAnswers();
                _status = PrivacyCheckStatus.Idle;
            }
            else
            {
                _status = PrivacyCheckStatus.Finished;
            }
        }

        // Runs inside the lock. The lists stay.
        private void ClearAnswers()
        {
            _answers = null;
            _dropAnswers = false;
            _dropLists = false;
        }

        // Runs inside the lock.
        private void ClearLists()
        {
            _muteList = null;
            _avoidList = null;
            _hasMuteList = false;
            _hasAvoidList = false;
        }
    }
}
