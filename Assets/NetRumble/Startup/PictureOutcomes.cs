// The outcome lines of gamer pictures: each picture read, each address read, and the pictures an account change forgot.
#nullable enable

using System.Collections.Generic;
using NetRumble.Adapters.Xbox;
using NetRumble.Screens;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the ends of the gamer pictures' adapter into outcome lines,
    /// through <see cref="OutcomeLog"/>. Each method writes the line of one end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each picture read gets one line when it ends: the signed-in player's own picture (<c>source=own</c>) or another
    /// player's download (<c>source=other</c>). Each read of picture addresses from the profiles of XBOX services gets
    /// one line with its counts, and a change of the account that forgot pictures gets one line with their count.
    /// </para>
    /// <para>
    /// A line never holds an Xbox user ID, a picture, a picture address or the raw detail of a result:
    /// it gives the status, the HRESULT, the HTTP status, words, counts and the time.
    /// </para>
    /// </remarks>
    internal static class PictureOutcomes
    {
        private const string PicturesArea = "pictures";

        public static void ResultsPictureRowEnded(ResultsPictureRowOutcome outcome)
        {
            OutcomeLog.Write(
                "results",
                "picture",
                "row",
                OutcomeFact.Word("source", outcome.IsLocalPlayer ? "own" : "other"),
                OutcomeFact.Word("requested", outcome.Requested ? "yes" : "no"),
                OutcomeFact.Word(
                    "outcome",
                    outcome.Masked && outcome.Shown ? "masked" : outcome.Shown ? "shown" : "fallback"),
                OutcomeFact.Milliseconds(outcome.Duration));
        }

        /// <summary>
        /// A picture read ended, such as <c>pictures read worked source=own ms=140</c> or
        /// <c>pictures read failed status=TimedOut source=other ms=10016</c>.
        /// </summary>
        public static void ReadEnded(GamerPictureEnd end)
        {
            var source = OutcomeFact.Word("source", end.Source == GamerPictureSource.Own ? "own" : "other");
            var time = OutcomeFact.Milliseconds(end.Duration);

            if (end.Result.Succeeded)
            {
                OutcomeLog.Write(PicturesArea, "read", "worked", source, time);
                return;
            }

            // A read with no failed call has no code, and a read that no server refused has no HTTP status.
            var facts = new List<OutcomeFact> { OutcomeFact.Status(end.Result.Status) };

            if (end.Code != 0)
            {
                facts.Add(OutcomeFact.Code(end.Code));
            }

            facts.Add(source);

            if (end.HttpStatus != 0)
            {
                facts.Add(OutcomeFact.Count("http", end.HttpStatus));
            }

            if (end.Problem != GamerPictureProblem.None)
            {
                facts.Add(OutcomeFact.Word("reason", OutcomeLog.WordOf(end.Problem.ToString())));
            }

            if (end.Problem == GamerPictureProblem.NotPicture)
            {
                facts.Add(OutcomeFact.Word("answer", OutcomeLog.WordOf(end.AnswerKind.ToString())));
                facts.Add(OutcomeFact.Count("bytes", end.AnswerBytes));
            }

            facts.Add(time);
            OutcomeLog.Write(PicturesArea, "read", "failed", facts.ToArray());
        }

        /// <summary>
        /// A read of picture addresses ended, such as <c>pictures addresses worked asked=3 with-address=3 ms=420</c> or
        /// <c>pictures addresses failed status=Failed code=0x8015DC12 asked=3 ms=380</c>.
        /// </summary>
        public static void AddressesEnded(GamerPictureAddressesEnd end)
        {
            var asked = OutcomeFact.Count("asked", end.Asked);
            var time = OutcomeFact.Milliseconds(end.Duration);

            if (end.Result.Succeeded)
            {
                OutcomeLog.Write(
                    PicturesArea,
                    "addresses",
                    "worked",
                    asked,
                    OutcomeFact.Count("with-address", end.Found),
                    time);
                return;
            }

            OutcomeLog.Write(
                PicturesArea,
                "addresses",
                "failed",
                OutcomeFact.Status(end.Result.Status),
                OutcomeFact.Code(end.Code),
                asked,
                time);
        }

        /// <summary>
        /// A change of the account forgot the kept pictures, such as <c>pictures cache cleared count=4</c>.
        /// </summary>
        public static void Forgot(int count)
            => OutcomeLog.Write(PicturesArea, "cache", "cleared", OutcomeFact.Count("count", count));
    }
}
