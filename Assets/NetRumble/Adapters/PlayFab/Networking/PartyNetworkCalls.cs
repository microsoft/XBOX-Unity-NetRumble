// Every call that the PlayFab adapter's Party network makes into the SDK's public lower-level Party layer,
// PartyCSharpSDK.SDK. Each call runs inside its own profiler marker, so a measurement shows the SDK's garbage apart
// from the PlayFab adapter's. The Party calls return Party's own error codes, where 0 is success (PartyCalls.Success).

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;
using Unity.Profiling;

namespace NetRumble.Adapters.PlayFab.Networking
{
    internal static class PartyNetworkCalls
    {
        private static readonly ProfilerMarker CreateNewNetworkMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyCreateNewNetwork");
        private static readonly ProfilerMarker SerializeDescriptorMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartySerializeNetworkDescriptor");
        private static readonly ProfilerMarker GetDescriptorMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkGetNetworkDescriptor");
        private static readonly ProfilerMarker DeserializeDescriptorMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyDeserializeNetworkDescriptor");
        private static readonly ProfilerMarker ConnectToNetworkMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyConnectToNetwork");
        private static readonly ProfilerMarker AuthenticateLocalUserMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkAuthenticateLocalUser");
        private static readonly ProfilerMarker CreateEndpointMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkCreateEndpoint");
        private static readonly ProfilerMarker LeaveNetworkMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkLeaveNetwork");
        private static readonly ProfilerMarker SetCustomContextMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkSetCustomContext");
        private static readonly ProfilerMarker GetCustomContextMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyNetworkGetCustomContext");
        private static readonly ProfilerMarker SendMessageMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyEndpointSendMessage");
        private static readonly ProfilerMarker IsLocalMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyEndpointIsLocal");
        private static readonly ProfilerMarker GetEntityIdMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyEndpointGetEntityId");
        private static readonly ProfilerMarker GetUniqueIdentifierMarker =
            new ProfilerMarker("PlayFabAdapter.Sdk.PartyEndpointGetUniqueIdentifier");

        // Asks Party's service to create a network, and gives its first descriptor at once, before the service answers.
        // That descriptor can only connect this device: Party cannot serialize it until the create has completed
        // (Party.h, CreateNewNetwork). The regions are null, so Party chooses the region with the lowest latency
        // (Party.h, CreateNewNetwork). The configuration and the invitation are reused objects of the caller.
        // The SDK copies them during the call. Party reports the end with a CreateNewNetworkCompleted state change
        // that carries the async identifier. The SDK holds the identifier with a GC handle until that state change.
        [HotPath]
        internal static uint CreateNewNetwork(
            PARTY_HANDLE party,
            PARTY_LOCAL_USER_HANDLE localUser,
            PARTY_NETWORK_CONFIGURATION configuration,
            PARTY_INVITATION_CONFIGURATION invitation,
            object asyncIdentifier,
            out PARTY_NETWORK_DESCRIPTOR descriptor)
        {
            CreateNewNetworkMarker.Begin();
            try
            {
                return SDK.PartyCreateNewNetwork(
                    party,
                    localUser,
                    configuration,
                    null,
                    invitation,
                    asyncIdentifier,
                    out descriptor,
                    out _);
            }
            finally
            {
                CreateNewNetworkMarker.End();
            }
        }

        // The text of a descriptor, which other players need to join the network. The SDK makes a new string.
        [HotPath]
        internal static uint SerializeDescriptor(PARTY_NETWORK_DESCRIPTOR descriptor, out string text)
        {
            SerializeDescriptorMarker.Begin();
            try
            {
                return SDK.PartySerializeNetworkDescriptor(descriptor, out text);
            }
            finally
            {
                SerializeDescriptorMarker.End();
            }
        }

        // The current descriptor of a network: when the network is connected,
        // and after Party moved it to another server (Party.h, GetNetworkDescriptor).
        [HotPath]
        internal static uint GetDescriptor(PARTY_NETWORK_HANDLE network, out PARTY_NETWORK_DESCRIPTOR descriptor)
        {
            GetDescriptorMarker.Begin();
            try
            {
                return SDK.PartyNetworkGetNetworkDescriptor(network, out descriptor);
            }
            finally
            {
                GetDescriptorMarker.End();
            }
        }

        [HotPath]
        internal static uint DeserializeDescriptor(string text, out PARTY_NETWORK_DESCRIPTOR descriptor)
        {
            DeserializeDescriptorMarker.Begin();
            try
            {
                return SDK.PartyDeserializeNetworkDescriptor(text, out descriptor);
            }
            finally
            {
                DeserializeDescriptorMarker.End();
            }
        }

        // Gives the network object at once. Party queues the later network
        // calls until the connection completes (Party.h, ConnectToNetwork).
        [HotPath]
        internal static uint ConnectToNetwork(
            PARTY_HANDLE party,
            PARTY_NETWORK_DESCRIPTOR descriptor,
            out PARTY_NETWORK_HANDLE network)
        {
            ConnectToNetworkMarker.Begin();
            try
            {
                return SDK.PartyConnectToNetwork(party, descriptor, null, out network);
            }
            finally
            {
                ConnectToNetworkMarker.End();
            }
        }

        // Party queues the calls that need an authenticated user, such as CreateEndpoint,
        // until this one completes (Party.h, AuthenticateLocalUser).
        [HotPath]
        internal static uint AuthenticateLocalUser(
            PARTY_NETWORK_HANDLE network,
            PARTY_LOCAL_USER_HANDLE localUser,
            string invitationId)
        {
            AuthenticateLocalUserMarker.Begin();
            try
            {
                return SDK.PartyNetworkAuthenticateLocalUser(network, localUser, invitationId, null);
            }
            finally
            {
                AuthenticateLocalUserMarker.End();
            }
        }

        // The local endpoint of the local user, with no properties.
        // The SDK takes properties only as a dictionary, so the PlayFab adapter gives none.
        [HotPath]
        internal static uint CreateEndpoint(
            PARTY_NETWORK_HANDLE network,
            PARTY_LOCAL_USER_HANDLE localUser,
            out PARTY_ENDPOINT_HANDLE endpoint)
        {
            CreateEndpointMarker.Begin();
            try
            {
                return SDK.PartyNetworkCreateEndpoint(network, localUser, null, null, out endpoint);
            }
            finally
            {
                CreateEndpointMarker.End();
            }
        }

        // Party delivers the traffic in flight, destroys the endpoints,
        // and then destroys the network (Party.h, LeaveNetwork).
        [HotPath]
        internal static uint LeaveNetwork(PARTY_NETWORK_HANDLE network)
        {
            LeaveNetworkMarker.Begin();
            try
            {
                return SDK.PartyNetworkLeaveNetwork(network, null);
            }
            finally
            {
                LeaveNetworkMarker.End();
            }
        }

        // The SDK keeps the context alive with a GC handle until the
        // context is set again, so set null before the network goes.
        [HotPath]
        internal static uint SetCustomContext(PARTY_NETWORK_HANDLE network, object context)
        {
            SetCustomContextMarker.Begin();
            try
            {
                return SDK.PartyNetworkSetCustomContext(network, context);
            }
            finally
            {
                SetCustomContextMarker.End();
            }
        }

        [HotPath]
        internal static uint GetCustomContext(PARTY_NETWORK_HANDLE network, out object context)
        {
            GetCustomContextMarker.Begin();
            try
            {
                return SDK.PartyNetworkGetCustomContext(network, out context);
            }
            finally
            {
                GetCustomContextMarker.End();
            }
        }

        // Sends one message from a buffer that the caller keeps pinned.
        // Party copies the bytes during the call, by default. targets: an array of exactly the targets,
        // or null to send to every remote endpoint of the network (Party.h, SendMessage). The SDK's overload
        // with a pointer puts the targets and the buffer on the stack, so it makes no garbage of its own.
        [HotPath]
        internal static uint SendMessage(
            PARTY_ENDPOINT_HANDLE localEndpoint,
            PARTY_ENDPOINT_HANDLE[] targets,
            PartyMessageDelivery delivery,
            PARTY_SEND_MESSAGE_QUEUING_CONFIGURATION queuing,
            IntPtr bytes,
            int length)
        {
            SendMessageMarker.Begin();
            try
            {
                return SDK.PartyEndpointSendMessage(
                    localEndpoint,
                    targets,
                    ToSendOptions(delivery),
                    queuing,
                    bytes,
                    (uint)length);
            }
            finally
            {
                SendMessageMarker.End();
            }
        }

        [HotPath]
        internal static uint IsLocal(PARTY_ENDPOINT_HANDLE endpoint, out bool isLocal)
        {
            IsLocalMarker.Begin();
            try
            {
                return SDK.PartyEndpointIsLocal(endpoint, out isLocal);
            }
            finally
            {
                IsLocalMarker.End();
            }
        }

        // The SDK makes a new string for each read, so the PlayFab adapter
        // reads it once for each endpoint, when the endpoint appears.
        [HotPath]
        internal static uint GetEntityId(PARTY_ENDPOINT_HANDLE endpoint, out string entityId)
        {
            GetEntityIdMarker.Begin();
            try
            {
                return SDK.PartyEndpointGetEntityId(endpoint, out entityId);
            }
            finally
            {
                GetEntityIdMarker.End();
            }
        }

        // The network-unique ID of the endpoint. It is the same on every device.
        // For a remote endpoint, the read always succeeds (Party.h).
        [HotPath]
        internal static uint GetUniqueIdentifier(PARTY_ENDPOINT_HANDLE endpoint, out ushort uniqueIdentifier)
        {
            GetUniqueIdentifierMarker.Begin();
            try
            {
                return SDK.PartyEndpointGetUniqueIdentifier(endpoint, out uniqueIdentifier);
            }
            finally
            {
                GetUniqueIdentifierMarker.End();
            }
        }

        // Party's send options for each kind of delivery. Every message copies its bytes, the default:
        // the SDK does not give the state change that returns a buffer that Party did not copy.
        [HotPath]
        internal static PARTY_SEND_MESSAGE_OPTIONS ToSendOptions(PartyMessageDelivery delivery)
        {
            switch (delivery)
            {
                case PartyMessageDelivery.UnreliableSequenced:
                    return PARTY_SEND_MESSAGE_OPTIONS.PARTY_SEND_MESSAGE_OPTIONS_SEQUENTIAL_DELIVERY;
                case PartyMessageDelivery.Reliable:
                    return PARTY_SEND_MESSAGE_OPTIONS.PARTY_SEND_MESSAGE_OPTIONS_GUARANTEED_DELIVERY;
                case PartyMessageDelivery.ReliableSequenced:
                    return PARTY_SEND_MESSAGE_OPTIONS.PARTY_SEND_MESSAGE_OPTIONS_GUARANTEED_DELIVERY
                        | PARTY_SEND_MESSAGE_OPTIONS.PARTY_SEND_MESSAGE_OPTIONS_SEQUENTIAL_DELIVERY;
                default:
                    return PARTY_SEND_MESSAGE_OPTIONS.PARTY_SEND_MESSAGE_OPTIONS_DEFAULT;
            }
        }

        // The delivery that Party used, from the options of a received message. Party may deliver a best-effort message
        // as guaranteed, never the other way (Party.h, PartyMessageReceivedOptions).
        [HotPath]
        internal static PartyMessageDelivery FromReceivedOptions(PARTY_MESSAGE_RECEIVED_OPTIONS options)
        {
            bool guaranteed =
                (options & PARTY_MESSAGE_RECEIVED_OPTIONS.PARTY_MESSAGE_RECEIVED_OPTIONS_GUARANTEED_DELIVERY) != 0;
            bool sequential =
                (options & PARTY_MESSAGE_RECEIVED_OPTIONS.PARTY_MESSAGE_RECEIVED_OPTIONS_SEQUENTIAL_DELIVERY) != 0;
            if (guaranteed)
            {
                return sequential ? PartyMessageDelivery.ReliableSequenced : PartyMessageDelivery.Reliable;
            }

            return sequential ? PartyMessageDelivery.UnreliableSequenced : PartyMessageDelivery.Unreliable;
        }
    }
}
