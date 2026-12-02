// DEVELOPMENT ONLY. --simulate-offline: the connection gate says "no network" for some seconds after the start.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Platform.Networking;
using NetRumble.Startup;
using UnityEngine;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// DEVELOPMENT ONLY. The development argument <c>--simulate-offline &lt;seconds&gt;</c>, or
    /// <c>--simulate-offline=&lt;seconds&gt;</c>, from 1 to 3600: for that long after the start, the game's gate of the
    /// device's connection says <see cref="ConnectivityStatus.NoNetwork"/>, and then it gives the real status again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The start-up gives this gate, in place of the real one, to every part of the game that reads the
    /// device's connection: the online account, which then skips the PlayFab sign-in; the main menu,
    /// which turns its online rows off; and the online entry and the openings of online play. So a run with no person
    /// and no system window shows the game's logic of play with no connection: the sign-in without PlayFab, Practice,
    /// and the PlayFab sign-in of the first online choice once the outage ends. It does not cut the device's network:
    /// the PlayFab adapter and the platform still reach their services, and the save folder syncs as usual.
    /// </para>
    /// <para>
    /// The start-up reads the argument once, and writes one outcome line with the seconds,
    /// or the line that it ignored the value; the line never repeats a value that it ignored. The end of the
    /// outage writes its own line. A release build does not compile this file, so it ignores the argument.
    /// </para>
    /// </remarks>
    internal sealed class SimulatedOutage : IConnectivity
    {
        /// <summary>The argument that sets the outage.</summary>
        public const string Argument = "--simulate-offline";

        private const int MostSeconds = 3600;
        private const string Area = "startup";
        private const string Step = "simulated-outage";

        private readonly IConnectivity _real;
        private readonly TimeSpan _end;
        private bool _ended;

        private SimulatedOutage(IConnectivity real, TimeSpan end)
        {
            _real = real;
            _end = end;
            _real.Changed += OnRealChanged;
        }

        /// <inheritdoc />
        public event Action? Changed;

        /// <inheritdoc />
        /// <remarks>
        /// <see cref="ConnectivityStatus.NoNetwork"/> until the outage ends, then the real gate's status.
        /// </remarks>
        public ConnectivityStatus Status => _ended ? _real.Status : ConnectivityStatus.NoNetwork;

        /// <inheritdoc />
        public bool IsSurelyOffline => !_ended || _real.IsSurelyOffline;

        /// <summary>
        /// The outage of the command line, over <paramref name="real"/>, or null when the command line does
        /// not ask for one, or when its value is not a whole number from 1 to 3600; the log then says why.
        /// </summary>
        /// <param name="real">The gate of the device's connection.</param>
        /// <param name="now">The time since the game started, from the clock of the start-up's update.</param>
        public static SimulatedOutage? FromCommandLine(IConnectivity real, TimeSpan now)
        {
            if (real is null)
            {
                throw new ArgumentNullException(nameof(real));
            }

            var value = ValueOf(Environment.GetCommandLineArgs());

            if (value is null)
            {
                return null;
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                || seconds < 1
                || seconds > MostSeconds)
            {
                OutcomeLog.Write(Area, Step, "ignored");
                Debug.LogWarning(
                    $"NetRumble start-up: {Argument} takes a whole number of seconds from 1 to {MostSeconds}, so the start-up ignores it.");
                return null;
            }

            OutcomeLog.Write(Area, Step, "set", OutcomeFact.Count("seconds", seconds));
            return new SimulatedOutage(real, now + TimeSpan.FromSeconds(seconds));
        }

        /// <summary>
        /// Ends the outage once its seconds have passed, and then tells the readers of the gate when the real
        /// status is not the one that the outage gave. Call it once a frame, after the update of the real gate.
        /// </summary>
        /// <param name="now">The time since the game started, from the same clock as the start.</param>
        public void Update(TimeSpan now)
        {
            if (_ended || now < _end)
            {
                return;
            }

            _ended = true;
            OutcomeLog.Write(Area, Step, "ended");

            if (_real.Status != ConnectivityStatus.NoNetwork)
            {
                Changed?.Invoke();
            }
        }

        // During the outage, the gate says "no network" whatever the real gate reads,
        // so a change of the real gate counts only after it.
        private void OnRealChanged()
        {
            if (_ended)
            {
                Changed?.Invoke();
            }
        }

        // The value of the first --simulate-offline: the rest of the argument after '=', or else the next argument.
        private static string? ValueOf(string[] arguments)
        {
            for (var index = 0; index < arguments.Length; index++)
            {
                var argument = arguments[index];

                if (argument.StartsWith(Argument + "=", StringComparison.Ordinal))
                {
                    return argument.Substring(Argument.Length + 1).Trim();
                }

                if (string.Equals(argument, Argument, StringComparison.Ordinal))
                {
                    return index + 1 < arguments.Length ? arguments[index + 1].Trim() : string.Empty;
                }
            }

            return null;
        }
    }
}
