// The one writer of NetRumble's outcome lines: a fixed-text line for each game event, for a log reader.
#nullable enable

using System;
using System.Globalization;
using System.Text;
using NetRumble.Platform;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// One fact of an outcome line: a key and a value. The value is a word, a name,
    /// a number or a code, never text from a player, a service or the platform.
    /// </summary>
    internal readonly struct OutcomeFact
    {
        private OutcomeFact(string key, string value)
        {
            Key = key;
            Value = value;
        }

        internal string Key { get; }

        internal string Value { get; }

        /// <summary><c>status=</c> and the name of the status, such as <c>status=WrongSandbox</c>.</summary>
        public static OutcomeFact Status(PlatformStatus status) => Name("status", status.ToString());

        /// <summary><c>code=</c> and an HRESULT in hexadecimal, such as <c>code=0x89245106</c>.</summary>
        public static OutcomeFact Code(int hresult)
            => new OutcomeFact("code", "0x" + hresult.ToString("X8", CultureInfo.InvariantCulture));

        public static OutcomeFact PartyError(uint errorCode)
            => new OutcomeFact("party-error", "0x" + errorCode.ToString("X8", CultureInfo.InvariantCulture));

        public static OutcomeFact PartyReason(bool disconnected)
            => Word("party-reason", disconnected ? "disconnected" : "other");

        /// <summary><c>ms=</c> and a duration in whole milliseconds.</summary>
        public static OutcomeFact Milliseconds(TimeSpan duration)
            => new OutcomeFact(
                "ms",
                ((long)Math.Max(0d, Math.Round(duration.TotalMilliseconds))).ToString(CultureInfo.InvariantCulture));

        /// <summary>A key and a count, such as <c>characters=12</c>.</summary>
        public static OutcomeFact Count(string key, int count)
            => new OutcomeFact(OutcomeLog.Word(key), count.ToString(CultureInfo.InvariantCulture));

        public static OutcomeFact Number(string key, decimal value)
            => new OutcomeFact(
                OutcomeLog.Word(key),
                value.ToString("0.############################", CultureInfo.InvariantCulture));

        /// <summary>
        /// A key and a word of lowercase letters, digits and hyphens, such as <c>reason=saves-not-ready</c>.
        /// </summary>
        public static OutcomeFact Word(string key, string word)
            => new OutcomeFact(OutcomeLog.Word(key), OutcomeLog.Word(word));

        /// <summary>A key and a value that the caller checked, or <c>invalid</c> when the check failed.</summary>
        public static OutcomeFact Checked(string key, string value, bool isValid)
            => new OutcomeFact(OutcomeLog.Word(key), isValid ? value : OutcomeLog.Invalid);

        /// <summary>
        /// A key and the name of a value of the code, such as <c>stage=SigningInToPlayFab</c>: letters and digits only.
        /// </summary>
        public static OutcomeFact Name(string key, string name)
            => new OutcomeFact(OutcomeLog.Word(key), OutcomeLog.Name(name));
    }

    /// <summary>
    /// Writes NetRumble's outcome lines: one line for each event of the start, the sign-in, the screens, gameplay
    /// effects and the end, so that a log reader judges a run from the player's log, and no person reads the screen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A line has the form <c>NR-OUTCOME &lt;area&gt; &lt;step&gt; &lt;outcome&gt; [key=value ...]</c>, for example
    /// <c>NR-OUTCOME account playfab-sign-in failed status=TimedOut kit=TimedOut code=0x00000000 ms=30012</c>.
    /// The area, the step, the outcome and the keys are words of lowercase letters, digits and hyphens.
    /// A value is a word, the name of a value of the code, a number or an HRESULT. A word or a name that breaks
    /// its rule becomes <c>invalid</c>, so no line can hold text from a player, a service or the platform:
    /// never a name, an ID, a token, a path or the raw detail of a <see cref="PlatformResult"/>.
    /// </para>
    /// <para>
    /// This class is the only writer of these lines. The adapters and the screens write none: they raise their
    /// results and events, and the start-up observes them and calls this class. Every build writes the lines,
    /// also a release build, but only at events, never in each frame. Each line allocates, as each log line does.
    /// </para>
    /// <para>
    /// Call it on the main thread.
    /// </para>
    /// </remarks>
    internal static class OutcomeLog
    {
        /// <summary>The text at the start of each outcome line.</summary>
        public const string Prefix = "NR-OUTCOME";

        /// <summary>The word that takes the place of a word or a name that breaks its rule.</summary>
        public const string Invalid = "invalid";

        private const int MaxWordLength = 48;
        private const string ConsoleFormat = "{0}";

        /// <summary>Writes one outcome line to the log, without a stack trace.</summary>
        /// <param name="area">The area, such as <c>startup</c> or <c>account</c>.</param>
        /// <param name="step">The step of the area, such as <c>playfab-sign-in</c>.</param>
        /// <param name="outcome">How the step ended, such as <c>worked</c> or <c>failed</c>.</param>
        /// <param name="facts">The facts of the line, in their order.</param>
        public static void Write(string area, string step, string outcome, params OutcomeFact[] facts)
        {
            var line = new StringBuilder(Prefix.Length + 64);
            line.Append(Prefix).Append(' ').Append(Word(area)).Append(' ').Append(Word(step)).Append(' ')
                .Append(Word(outcome));

            foreach (var fact in facts ?? Array.Empty<OutcomeFact>())
            {
                line.Append(' ').Append(fact.Key).Append('=').Append(fact.Value);
            }

            // The line goes in as an argument, never as the format, so a brace stays text.
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, ConsoleFormat, line.ToString());
        }

        /// <summary>The word of a name of the code, such as <c>host-match</c> for <c>HostMatch</c>.</summary>
        public static string WordOf(string name)
        {
            if (Name(name) == Invalid)
            {
                return Invalid;
            }

            var word = new StringBuilder(name.Length + 4);

            for (var index = 0; index < name.Length; index++)
            {
                var character = name[index];

                if (char.IsUpper(character) && index > 0)
                {
                    word.Append('-');
                }

                word.Append(char.ToLowerInvariant(character));
            }

            return Word(word.ToString());
        }

        /// <summary>
        /// <paramref name="text"/> when it is a word of lowercase ASCII letters,
        /// digits and hyphens, else <see cref="Invalid"/>.
        /// </summary>
        internal static string Word(string? text)
            => Follows(text, allowsUpper: false, allowsHyphen: true) ? text! : Invalid;

        /// <summary>
        /// <paramref name="text"/> when it is a name of ASCII letters and digits, else <see cref="Invalid"/>.
        /// </summary>
        internal static string Name(string? text)
            => Follows(text, allowsUpper: true, allowsHyphen: false) ? text! : Invalid;

        private static bool Follows(string? text, bool allowsUpper, bool allowsHyphen)
        {
            if (string.IsNullOrEmpty(text) || text!.Length > MaxWordLength)
            {
                return false;
            }

            foreach (var character in text)
            {
                var allowed = (character >= 'a' && character <= 'z')
                    || (character >= '0' && character <= '9')
                    || (allowsUpper && character >= 'A' && character <= 'Z')
                    || (allowsHyphen && character == '-');

                if (!allowed)
                {
                    return false;
                }
            }

            return text[0] != '-';
        }
    }
}
