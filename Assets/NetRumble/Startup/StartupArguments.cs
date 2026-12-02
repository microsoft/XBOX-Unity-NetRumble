// The start-up's command-line arguments for development runs: Practice, the quick sign-in, the mask and the match time.
// Ported from Godot NetRumble identity_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>The start-up's arguments from the command line.</summary>
    /// <remarks>
    /// <para>
    /// <c>--practice</c> starts the platform's sign-in, and then Practice, for the player. It makes the
    /// player ready in the first lobby, so a Practice match starts as soon as the player is signed in.
    /// </para>
    /// <para>
    /// For a run that a person or a test judges from the log, <c>--quick-signin</c> makes the sign-in
    /// screen start the platform's sign-in at once, and then the player stays on the main menu.
    /// <c>--mask-identity</c> makes the screens show each player's name, and each value that identifies an
    /// account, a device or a title, as X characters, so that a screenshot holds no identity.
    /// </para>
    /// <para>
    /// <c>--match-seconds &lt;n&gt;</c>, or <c>--match-seconds=&lt;n&gt;</c>, gives each match a
    /// time limit of n seconds, from 30 to 600, so an unattended run reaches the end of a match.
    /// The start-up refuses another value with a line in the log, and the matches keep their own
    /// time limit.
    /// </para>
    /// <para>
    /// Only development builds and the Editor use the arguments. A release build ignores them,
    /// and says so in the log.
    /// </para>
    /// </remarks>
    internal sealed class StartupArguments
    {
        /// <summary>The argument that starts a Practice match at once.</summary>
        public const string PracticeArgument = "--practice";

        /// <summary>The argument that starts the platform's sign-in at once.</summary>
        public const string QuickSignInArgument = "--quick-signin";

        /// <summary>The argument that makes the screens mask identities.</summary>
        public const string MaskIdentityArgument = "--mask-identity";

        /// <summary>The argument that gives each match a time limit, in seconds.</summary>
        public const string MatchSecondsArgument = "--match-seconds";

        /// <summary>The shortest time limit that <see cref="MatchSecondsArgument"/> takes, in seconds.</summary>
        public const int ShortestMatchSeconds = 30;

        /// <summary>The longest time limit that <see cref="MatchSecondsArgument"/> takes, in seconds.</summary>
        public const int LongestMatchSeconds = 600;

        private StartupArguments(bool startsPractice, Flags flags, int? matchSeconds, bool refusedMatchSeconds)
        {
            StartsPractice = startsPractice;
            QuickSignIn = (flags & Flags.QuickSignIn) != 0;
            MasksIdentity = (flags & Flags.MaskIdentity) != 0;
            GivenFlags = flags;
            MatchSeconds = matchSeconds;
            RefusedMatchSeconds = refusedMatchSeconds;
        }

        [Flags]
        private enum Flags
        {
            None = 0,
            QuickSignIn = 1,
            MaskIdentity = 2,
        }

        /// <summary>True when the command line asks for a Practice match at once.</summary>
        public bool StartsPractice { get; }

        /// <summary>True when the command line asks for the platform's sign-in at once.</summary>
        public bool QuickSignIn { get; }

        /// <summary>True when the screens mask identities.</summary>
        public bool MasksIdentity { get; }

        /// <summary>
        /// The time limit of each match, from 30 to 600 seconds, or null when the matches keep the time limit of their
        /// rules.
        /// </summary>
        public int? MatchSeconds { get; }

        /// <summary>The flags that the command line gave, also those that the start-up does not use.</summary>
        private Flags GivenFlags { get; }

        /// <summary>
        /// True when the command line gives a time limit that is not a whole number of seconds from 30 to 600.
        /// </summary>
        public bool RefusedMatchSeconds { get; }

        /// <summary>Reads the arguments of this process.</summary>
        public static StartupArguments FromCommandLine() => Parse(Environment.GetCommandLineArgs());

        /// <summary>
        /// Finds the start-up's arguments. The first value of <c>--match-seconds</c> counts.
        /// A value is the rest of the argument after '=', or else
        /// the next argument, which then counts as nothing else.
        /// </summary>
        public static StartupArguments Parse(IReadOnlyList<string> arguments)
        {
            if (arguments is null)
            {
                throw new ArgumentNullException(nameof(arguments));
            }

            var startsPractice = false;
            var flags = Flags.None;
            string? secondsText = null;
            var hasMatchSecondsArgument = false;

            for (var i = 0; i < arguments.Count; i++)
            {
                var argument = arguments[i];

                if (string.Equals(argument, PracticeArgument, StringComparison.Ordinal))
                {
                    startsPractice = true;
                }
                else if (FlagOf(argument) is var flag && flag != Flags.None)
                {
                    flags |= flag;
                }
                else if (TryTakeValue(arguments, ref i, MatchSecondsArgument, out var seconds))
                {
                    secondsText ??= seconds;
                    hasMatchSecondsArgument = true;
                }
            }

            var matchSeconds = MatchSecondsOf(secondsText);
            return new StartupArguments(
                startsPractice,
                flags,
                matchSeconds,
                hasMatchSecondsArgument && matchSeconds is null);
        }

        private static Flags FlagOf(string argument) => argument switch
        {
            QuickSignInArgument => Flags.QuickSignIn,
            MaskIdentityArgument => Flags.MaskIdentity,
            _ => Flags.None,
        };

        /// <summary>
        /// Takes the value of an argument with the name <paramref name="name"/>: the rest of the argument after '=', or
        /// else the next argument, which then counts as nothing else. The value is null when the argument comes last.
        /// </summary>
        /// <returns>
        /// False, with <paramref name="index"/> unchanged,
        /// when the argument at <paramref name="index"/> is another one.
        /// </returns>
        public static bool TryTakeValue(IReadOnlyList<string> arguments, ref int index, string name, out string? value)
        {
            var argument = arguments[index];

            if (argument.StartsWith(name + "=", StringComparison.Ordinal))
            {
                value = argument.Substring(name.Length + 1);
                return true;
            }

            if (!string.Equals(argument, name, StringComparison.Ordinal))
            {
                value = null;
                return false;
            }

            value = index + 1 < arguments.Count ? arguments[++index] : null;
            return true;
        }

        /// <summary>A time limit of whole seconds, in digits only, from 30 to 600; otherwise null.</summary>
        private static int? MatchSecondsOf(string? text)
            => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                && seconds >= ShortestMatchSeconds
                && seconds <= LongestMatchSeconds
                    ? seconds
                    : (int?)null;

        /// <summary>
        /// Logs that a release build ignores the start-up's arguments, when the command line gives any.
        /// The log does not repeat their values, because they come from outside the game.
        /// </summary>
        public void WarnIgnored()
        {
            if (StartsPractice || GivenFlags != Flags.None || MatchSeconds.HasValue || RefusedMatchSeconds)
            {
                Debug.LogWarning(
                    $"NetRumble start-up: {PracticeArgument}, {QuickSignInArgument}, {MaskIdentityArgument} and "
                    + $"{MatchSecondsArgument} work only in development builds, so this build ignores them.");
            }
        }
    }
}