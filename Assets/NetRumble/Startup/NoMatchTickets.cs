// The match tickets of a build with no matchmaking adapter yet: each ticket fails at once, and none is ever owed.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Startup
{
    /// <summary>
    /// The match tickets of a build that has no matchmaking adapter yet.
    /// The shared cleanup needs a ticket service, and Host Match and Join Match use no ticket.
    /// Each ticket that a flow makes stops in the next update with <see cref="TicketStopReason.Failed"/>,
    /// with its clean-up done, and it never matches. The build never owes a ticket.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It keeps the rules of <see cref="IMatchTickets"/>: a ticket's view starts as the service would start it,
    /// the next update raises <see cref="TicketChanged"/> with the final view, and a released ticket
    /// settles only in an update after that event. The matchmaking adapter replaces it when it comes.
    /// </para>
    /// <para>The start-up calls <see cref="Update"/> once a frame. Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class NoMatchTickets : IMatchTickets
    {
        private readonly Dictionary<long, Ticket> _tickets = new Dictionary<long, Ticket>();
        private readonly List<long> _settled = new List<long>();
        private readonly List<TicketHandle> _changed = new List<TicketHandle>();
        private long _lastTicket;

        /// <inheritdoc />
        public event Action<TicketHandle>? TicketChanged;

        /// <inheritdoc />
        /// <remarks>Always false: no ticket reaches a service.</remarks>
        public bool OwesCleanup => false;

        /// <inheritdoc />
        public TicketHandle Create(
            LobbyHandle groupLobby,
            IReadOnlyList<PlayerKey> otherMembers,
            Deadline searchDeadline)
            => Add(TicketView.Creating());

        /// <inheritdoc />
        public TicketHandle Join(string ticketId, Deadline searchDeadline) => Add(TicketView.Joining(ticketId));

        /// <inheritdoc />
        /// <remarks>The search has stopped already, or it stops in the next update.</remarks>
        public void RequestCancel(TicketHandle ticket)
        {
        }

        /// <inheritdoc />
        public void Release(TicketHandle ticket)
        {
            if (_tickets.TryGetValue(ticket.Value, out var held))
            {
                held.Released = true;
            }
        }

        /// <inheritdoc />
        public bool TryRead(TicketHandle ticket, out TicketView view)
        {
            if (_tickets.TryGetValue(ticket.Value, out var held))
            {
                view = held.View;
                return true;
            }

            view = default;
            return false;
        }

        /// <inheritdoc />
        public bool IsSettled(TicketHandle ticket) => !_tickets.ContainsKey(ticket.Value);

        /// <summary>
        /// Settles each released ticket whose final view the caller has seen,
        /// then stops each new ticket and raises its event. Call it once a frame.
        /// </summary>
        public void Update()
        {
            foreach (var pair in _tickets)
            {
                var ticket = pair.Value;

                if (ticket.Released && ticket.Announced)
                {
                    _settled.Add(pair.Key);
                }
                else if (!ticket.Announced)
                {
                    ticket.View = TicketView.Stopped(TicketStopReason.Failed, TicketCleanup.Done);
                    ticket.Announced = true;
                    _changed.Add(new TicketHandle(pair.Key));
                }
            }

            foreach (var value in _settled)
            {
                _tickets.Remove(value);
            }

            _settled.Clear();

            // The events go out after the list is settled, so a handler may release a ticket or make a new one.
            for (var index = 0; index < _changed.Count; index++)
            {
                TicketChanged?.Invoke(_changed[index]);
            }

            _changed.Clear();
        }

        private TicketHandle Add(TicketView first)
        {
            _lastTicket++;
            _tickets.Add(_lastTicket, new Ticket(first));
            return new TicketHandle(_lastTicket);
        }

        private sealed class Ticket
        {
            public Ticket(TicketView view) => View = view;

            public TicketView View { get; set; }

            public bool Announced { get; set; }

            public bool Released { get; set; }
        }
    }
}
