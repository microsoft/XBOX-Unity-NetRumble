using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Networking
{
    // Every call that the PlayFab adapter makes into the SDK's public lower-level Party layer, PartyCSharpSDK.SDK,
    // and the one SDK call that gives Party its title ID.
    // Each call runs inside its own profiler marker, so a measurement shows the SDK's garbage apart from the PlayFab
    // adapter's. The Party calls return Party's own error codes, where 0 is success.
    internal static class PartyCalls
    {
        internal const uint Success = 0;

        private static readonly ProfilerMarker GetTitleIdMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PFEntity.GetTitleId");
        private static readonly ProfilerMarker InitializeMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyInitialize");
        private static readonly ProfilerMarker CleanupMarker = new ProfilerMarker("PlayFabAdapter.Sdk.PartyCleanup");
        private static readonly ProfilerMarker CreateLocalUserMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyCreateLocalUser");
        private static readonly ProfilerMarker DestroyLocalUserMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyDestroyLocalUser");
        private static readonly ProfilerMarker GetLocalDeviceMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyGetLocalDevice");
        private static readonly ProfilerMarker CreateChatControlMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyDeviceCreateChatControl");
        private static readonly ProfilerMarker StartProcessingMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyStartProcessingStateChanges");
        private static readonly ProfilerMarker FinishProcessingMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyFinishProcessingStateChanges");
        private static readonly ProfilerMarker IsLocalMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlIsLocal");
        private static readonly ProfilerMarker GetEntityIdMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlGetEntityId");
        private static readonly ProfilerMarker SetCustomContextMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetCustomContext");
        private static readonly ProfilerMarker GetCustomContextMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlGetCustomContext");
        private static readonly ProfilerMarker SetAudioInputMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetAudioInput");
        private static readonly ProfilerMarker SetAudioOutputMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetAudioOutput");
        private static readonly ProfilerMarker SetPermissionsMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetPermissions");
        private static readonly ProfilerMarker SetIncomingAudioMutedMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetIncomingAudioMuted");
        private static readonly ProfilerMarker SetIncomingTextMutedMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetIncomingTextMuted");
        private static readonly ProfilerMarker SendTextMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSendText");
        private static readonly ProfilerMarker GetNetworksMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyGetNetworks");
        private static readonly ProfilerMarker GetChatControlNetworksMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlGetNetworks");
        private static readonly ProfilerMarker ConnectChatControlMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkConnectChatControl");
        private static readonly ProfilerMarker DisconnectChatControlMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkDisconnectChatControl");
        private static readonly ProfilerMarker SetAudioRenderVolumeMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetAudioRenderVolume");
        private static readonly ProfilerMarker SetAudioInputMutedMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetAudioInputMuted");
        private static readonly ProfilerMarker GetChatIndicatorMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlGetChatIndicator");
        private static readonly ProfilerMarker GetLocalChatIndicatorMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlGetLocalChatIndicator");
        private static readonly ProfilerMarker SetTranscriptionOptionsMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyChatControlSetTranscriptionOptions");

        [HotPath]
        internal static PF.PFResult<string> GetTitleId(PF.PFEntity entity)
        {
            GetTitleIdMarker.Begin();
            try
            {
                return entity.GetTitleId();
            }
            finally
            {
                GetTitleIdMarker.End();
            }
        }

        [HotPath]
        internal static uint Initialize(string titleId, out PARTY_HANDLE party)
        {
            InitializeMarker.Begin();
            try
            {
                return SDK.PartyInitialize(titleId, out party);
            }
            finally
            {
                InitializeMarker.End();
            }
        }

        [HotPath]
        internal static uint Cleanup(PARTY_HANDLE party)
        {
            CleanupMarker.Begin();
            try
            {
                return SDK.PartyCleanup(party);
            }
            finally
            {
                CleanupMarker.End();
            }
        }

        [HotPath]
        internal static uint CreateLocalUser(
            PARTY_HANDLE party,
            PF.PFEntity entity,
            out PARTY_LOCAL_USER_HANDLE localUser)
        {
            CreateLocalUserMarker.Begin();
            try
            {
                return SDK.PartyCreateLocalUser(party, entity, out localUser);
            }
            finally
            {
                CreateLocalUserMarker.End();
            }
        }

        [HotPath]
        internal static uint DestroyLocalUser(PARTY_HANDLE party, PARTY_LOCAL_USER_HANDLE localUser)
        {
            DestroyLocalUserMarker.Begin();
            try
            {
                return SDK.PartyDestroyLocalUser(party, localUser, null);
            }
            finally
            {
                DestroyLocalUserMarker.End();
            }
        }

        [HotPath]
        internal static uint GetLocalDevice(PARTY_HANDLE party, out PARTY_DEVICE_HANDLE localDevice)
        {
            GetLocalDeviceMarker.Begin();
            try
            {
                return SDK.PartyGetLocalDevice(party, out localDevice);
            }
            finally
            {
                GetLocalDeviceMarker.End();
            }
        }

        // The language is null, so Party uses the player's language from the platform (Party.h, lines 7328-7330).
        [HotPath]
        internal static uint CreateChatControl(PARTY_DEVICE_HANDLE localDevice, PARTY_LOCAL_USER_HANDLE localUser)
        {
            CreateChatControlMarker.Begin();
            try
            {
                return SDK.PartyDeviceCreateChatControl(localDevice, localUser, null, null, out _);
            }
            finally
            {
                CreateChatControlMarker.End();
            }
        }

        [HotPath]
        internal static uint StartProcessingStateChanges(PARTY_HANDLE party, out List<PARTY_STATE_CHANGE> stateChanges)
        {
            StartProcessingMarker.Begin();
            try
            {
                return SDK.PartyStartProcessingStateChanges(party, out stateChanges);
            }
            finally
            {
                StartProcessingMarker.End();
            }
        }

        [HotPath]
        internal static uint FinishProcessingStateChanges(PARTY_HANDLE party, List<PARTY_STATE_CHANGE> stateChanges)
        {
            FinishProcessingMarker.Begin();
            try
            {
                return SDK.PartyFinishProcessingStateChanges(party, stateChanges);
            }
            finally
            {
                FinishProcessingMarker.End();
            }
        }

        [HotPath]
        internal static uint IsLocal(PARTY_CHAT_CONTROL_HANDLE chatControl, out bool isLocal)
        {
            IsLocalMarker.Begin();
            try
            {
                return SDK.PartyChatControlIsLocal(chatControl, out isLocal);
            }
            finally
            {
                IsLocalMarker.End();
            }
        }

        [HotPath]
        internal static uint GetEntityId(PARTY_CHAT_CONTROL_HANDLE chatControl, out string entityId)
        {
            GetEntityIdMarker.Begin();
            try
            {
                return SDK.PartyChatControlGetEntityId(chatControl, out entityId);
            }
            finally
            {
                GetEntityIdMarker.End();
            }
        }

        // The SDK keeps the context alive with a GC handle until the
        // context is set again, so set null before the chat control goes.
        [HotPath]
        internal static uint SetCustomContext(PARTY_CHAT_CONTROL_HANDLE chatControl, object context)
        {
            SetCustomContextMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetCustomContext(chatControl, context);
            }
            finally
            {
                SetCustomContextMarker.End();
            }
        }

        [HotPath]
        internal static uint GetCustomContext(PARTY_CHAT_CONTROL_HANDLE chatControl, out object context)
        {
            GetCustomContextMarker.Begin();
            try
            {
                return SDK.PartyChatControlGetCustomContext(chatControl, out context);
            }
            finally
            {
                GetCustomContextMarker.End();
            }
        }

        [HotPath]
        internal static uint SetAudioInput(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_AUDIO_DEVICE_SELECTION_TYPE selection,
            string selectionContext)
        {
            SetAudioInputMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetAudioInput(localChatControl, selection, selectionContext, null);
            }
            finally
            {
                SetAudioInputMarker.End();
            }
        }

        [HotPath]
        internal static uint SetAudioOutput(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_AUDIO_DEVICE_SELECTION_TYPE selection,
            string selectionContext)
        {
            SetAudioOutputMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetAudioOutput(localChatControl, selection, selectionContext, null);
            }
            finally
            {
                SetAudioOutputMarker.End();
            }
        }

        [HotPath]
        internal static uint SetPermissions(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_CHAT_CONTROL_HANDLE remoteChatControl,
            PARTY_CHAT_PERMISSION_OPTIONS permissions)
        {
            SetPermissionsMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetPermissions(localChatControl, remoteChatControl, permissions);
            }
            finally
            {
                SetPermissionsMarker.End();
            }
        }

        [HotPath]
        internal static uint SetIncomingAudioMuted(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_CHAT_CONTROL_HANDLE remoteChatControl,
            bool muted)
        {
            SetIncomingAudioMutedMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetIncomingAudioMuted(localChatControl, remoteChatControl, muted);
            }
            finally
            {
                SetIncomingAudioMutedMarker.End();
            }
        }

        [HotPath]
        internal static uint SetIncomingTextMuted(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_CHAT_CONTROL_HANDLE remoteChatControl,
            bool muted)
        {
            SetIncomingTextMutedMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetIncomingTextMuted(localChatControl, remoteChatControl, muted);
            }
            finally
            {
                SetIncomingTextMutedMarker.End();
            }
        }

        // The recipients array holds exactly the recipients. The send has no data buffers.
        [HotPath]
        internal static uint SendText(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_CHAT_CONTROL_HANDLE[] recipients,
            string text)
        {
            SendTextMarker.Begin();
            try
            {
                return SDK.PartyChatControlSendText(localChatControl, recipients, text, null);
            }
            finally
            {
                SendTextMarker.End();
            }
        }

        // The networks of the local device. The SDK makes a new array for each call.
        [HotPath]
        internal static uint GetNetworks(PARTY_HANDLE party, out PARTY_NETWORK_HANDLE[] networks)
        {
            GetNetworksMarker.Begin();
            try
            {
                return SDK.PartyGetNetworks(party, out networks);
            }
            finally
            {
                GetNetworksMarker.End();
            }
        }

        // The networks to which the chat control is connected. The SDK makes a new array for each call.
        [HotPath]
        internal static uint GetNetworks(PARTY_CHAT_CONTROL_HANDLE chatControl, out PARTY_NETWORK_HANDLE[] networks)
        {
            GetChatControlNetworksMarker.Begin();
            try
            {
                return SDK.PartyChatControlGetNetworks(chatControl, out networks);
            }
            finally
            {
                GetChatControlNetworksMarker.End();
            }
        }

        // Party reports the end with a ConnectChatControlCompleted state change.
        [HotPath]
        internal static uint ConnectChatControl(
            PARTY_NETWORK_HANDLE network,
            PARTY_CHAT_CONTROL_HANDLE localChatControl)
        {
            ConnectChatControlMarker.Begin();
            try
            {
                return SDK.PartyNetworkConnectChatControl(network, localChatControl, null);
            }
            finally
            {
                ConnectChatControlMarker.End();
            }
        }

        // Party reports the end with a DisconnectChatControlCompleted state change.
        [HotPath]
        internal static uint DisconnectChatControl(
            PARTY_NETWORK_HANDLE network,
            PARTY_CHAT_CONTROL_HANDLE localChatControl)
        {
            DisconnectChatControlMarker.Begin();
            try
            {
                return SDK.PartyNetworkDisconnectChatControl(network, localChatControl, null);
            }
            finally
            {
                DisconnectChatControlMarker.End();
            }
        }

        // A muted input captures no audio, whatever the chat permissions allow (Party.h, lines 10068-10085).
        [HotPath]
        internal static uint SetAudioInputMuted(PARTY_CHAT_CONTROL_HANDLE localChatControl, bool muted)
        {
            SetAudioInputMutedMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetAudioInputMuted(localChatControl, muted);
            }
            finally
            {
                SetAudioInputMutedMarker.End();
            }
        }

        [HotPath]
        internal static uint SetAudioRenderVolume(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_CHAT_CONTROL_HANDLE remoteChatControl,
            float volume)
        {
            SetAudioRenderVolumeMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetAudioRenderVolume(localChatControl, remoteChatControl, volume);
            }
            finally
            {
                SetAudioRenderVolumeMarker.End();
            }
        }

        [HotPath]
        internal static uint GetChatIndicator(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_CHAT_CONTROL_HANDLE remoteChatControl,
            out PARTY_CHAT_CONTROL_CHAT_INDICATOR indicator)
        {
            GetChatIndicatorMarker.Begin();
            try
            {
                return SDK.PartyChatControlGetChatIndicator(localChatControl, remoteChatControl, out indicator);
            }
            finally
            {
                GetChatIndicatorMarker.End();
            }
        }

        [HotPath]
        internal static uint GetLocalChatIndicator(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            out PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR indicator)
        {
            GetLocalChatIndicatorMarker.Begin();
            try
            {
                return SDK.PartyChatControlGetLocalChatIndicator(localChatControl, out indicator);
            }
            finally
            {
                GetLocalChatIndicatorMarker.End();
            }
        }

        // Party reports the end with a SetTranscriptionOptionsCompleted state change. The call has no async identifier,
        // so the SDK allocates no GC handle for it.
        [HotPath]
        internal static uint SetTranscriptionOptions(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS options)
        {
            SetTranscriptionOptionsMarker.Begin();
            try
            {
                return SDK.PartyChatControlSetTranscriptionOptions(localChatControl, options, null);
            }
            finally
            {
                SetTranscriptionOptionsMarker.End();
            }
        }
    }
}
