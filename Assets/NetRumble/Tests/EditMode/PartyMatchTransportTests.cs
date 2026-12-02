#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform.Networking;
using NUnit.Framework;

namespace NetRumble.Tests.EditMode
{
    public sealed class PartyMatchTransportTests
    {
        private readonly List<string> _events = new List<string>();

        [SetUp]
        public void ClearEvents() => _events.Clear();

        [Test]
        public void JoinsComeOutInOrderWhenAHandlerRemovesAPeer()
        {
            var transport = StartHost(new TestSender());
            transport.OnPlayerJoined(Player("GuestA", 1));
            transport.OnPlayerJoined(Player("GuestB", 2));
            transport.OnPlayerJoined(Player("GuestC", 3));
            transport.PeerJoined += peerId =>
            {
                if (peerId == Guest(1))
                {
                    transport.DisconnectPeer(Guest(3));
                }
            };

            transport.Raise();

            Assert.That(
                _events,
                Is.EqualTo(new[] { Joined(Guest(1)), Joined(Guest(2)), Joined(Guest(3)), Left(Guest(3)) }));
        }

        [Test]
        public void PeerThatLeavesBeforeTheUpdateIsNeverRaised()
        {
            var transport = StartHost(new TestSender());
            transport.OnPlayerJoined(Player("GuestA", 1));
            transport.OnPlayerJoined(Player("GuestB", 2));
            transport.OnPlayerLeft(Player("GuestA", 1));

            transport.Raise();

            Assert.That(_events, Is.EqualTo(new[] { Joined(Guest(2)) }));
        }

        [Test]
        public void GuestHearsTheHostLeaveBeforeTheMatchEnds()
        {
            var transport = Start(new TestSender(), isHost: false, host: "Host", kitPeerId: 1);
            transport.OnPlayerJoined(Player("Host", 0));
            transport.OnPlayerJoined(Player("GuestB", 2));
            transport.Raise();

            transport.OnPlayerLeft(Player("Host", 0));
            transport.Raise();

            var host = MatchTransport.HostPeerId;
            Assert.That(_events, Is.EqualTo(new[] { Joined(host), Left(host), Lost(ConnectionEndReason.HostLeft) }));
        }

        [Test]
        public void NetworkEndRaisesEveryDepartureBeforeTheLoss()
        {
            var transport = StartHost(new TestSender());
            transport.OnPlayerJoined(Player("GuestA", 1));
            transport.OnPlayerJoined(Player("GuestB", 2));
            transport.Raise();
            _events.Clear();

            transport.End(new ConnectionEnd(ConnectionEndReason.Failed, "The test ended the network."));
            transport.Raise();

            Assert.That(
                _events,
                Is.EqualTo(new[] { Left(Guest(1)), Left(Guest(2)), Lost(ConnectionEndReason.Failed) }));
        }

        [Test]
        public void TooManyPlayersEndTheMatch()
        {
            var transport = StartHost(new TestSender());
            ConnectionEnd? loss = null;
            transport.NetworkLost += end => loss = end;

            Assert.DoesNotThrow(() =>
            {
                for (var kitPeerId = 0; kitPeerId <= PartyNetworkSettings.MaxPlayersLimit; kitPeerId++)
                {
                    transport.OnPlayerJoined(Player("Guest" + kitPeerId, kitPeerId));
                }

                transport.Raise();
            });

            Assert.That(
                _events.FindAll(text => text.StartsWith("joined")).Count,
                Is.EqualTo(PartyNetworkSettings.MaxPlayersLimit));
            Assert.That(_events[_events.Count - 1], Is.EqualTo(Lost(ConnectionEndReason.Lost)));
            Assert.That(loss!.Value.Diagnostics, Does.Contain("more players"));
        }

        [Test]
        public void RefusedReliableMessageRemovesThePeerOnTheHost()
        {
            var sender = new TestSender { RefusedKitPeerId = 2 };
            var transport = StartHost(sender);
            transport.OnPlayerJoined(Player("GuestA", 1));
            transport.OnPlayerJoined(Player("GuestB", 2));
            transport.Raise();
            var targets = new[] { Guest(1), Guest(2) };
            var message = new byte[] { 1 };

            transport.Send(targets, message, MessageDelivery.Reliable);
            transport.Raise();
            transport.Send(targets, message, MessageDelivery.Reliable);

            Assert.That(_events[_events.Count - 1], Is.EqualTo(Left(Guest(2))));
            Assert.That(sender.Sends, Is.EqualTo(new[] { 1, 2, 1 }));
        }

        private PartyMatchTransport StartHost(TestSender sender)
            => Start(sender, isHost: true, host: null, kitPeerId: 0);

        private PartyMatchTransport Start(TestSender sender, bool isHost, string? host, int kitPeerId)
        {
            var hostEntity = host is null ? default : Entity(host);
            var transport = new PartyMatchTransport(sender, new PartyInbox(), isHost, hostEntity, PlayerKey.None);
            transport.PeerJoined += peerId => _events.Add(Joined(peerId));
            transport.PeerLeft += peerId => _events.Add(Left(peerId));
            transport.NetworkLost += end => _events.Add(Lost(end.Reason));
            Assert.That(transport.Connect(kitPeerId), Is.True);
            transport.HandOut();
            return transport;
        }

        private static int Guest(int kitPeerId) => PartyMatchTransport.FirstGuestPeerId + kitPeerId;

        private static NetworkPlayer Player(string entity, int kitPeerId)
            => new NetworkPlayer(Entity(entity), kitPeerId);

        private static EntityId Entity(string text)
        {
            Assert.That(EntityId.FromText(text, out var entity).Failed, Is.False);
            return entity;
        }

        private static string Joined(int peerId) => "joined " + peerId;

        private static string Left(int peerId) => "left " + peerId;

        private static string Lost(ConnectionEndReason reason) => "lost " + reason;

        private sealed class TestSender : IPartyPeerSender
        {
            public List<int> Sends { get; } = new List<int>();

            public int RefusedKitPeerId { get; set; } = -1;

            public KitResult SendTo(int peerId, ReadOnlySpan<byte> bytes, PartyMessageDelivery delivery)
            {
                Sends.Add(peerId);
                return peerId == RefusedKitPeerId ? KitResult.Failure(KitErrorCode.SdkError) : KitResult.Success;
            }
        }
    }
}
