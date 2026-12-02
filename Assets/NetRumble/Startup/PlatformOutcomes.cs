// The outcome lines of the platform flows: the start, the title check, the online sign-in, screens, focus, and the end.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;
using NetRumble.Screens;
using NetRumble.Screens.Focus;
using NetRumble.Text;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the results and events of the start, the online sign-in, the screens and the end into outcome lines,
    /// through <see cref="OutcomeLog"/>. Each method writes the lines of one event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lines hold the names of statuses, the parts of the title check, codes, counts and times.
    /// They never hold the raw detail of a <see cref="PlatformResult"/>, which can name a title, a sandbox or a path,
    /// and never a player's name. A count of characters says how long a name is, never what it is. The lines of
    /// the screens and the focus name a screen by its type and a control by its fixed name, never by its words.
    /// </para>
    /// </remarks>
    internal static class PlatformOutcomes
    {
        internal const string StartupArea = "startup";
        private const string SignInArea = "signin";
        private const string AccountArea = "account";
        private const string ScreenArea = "screen";
        private const string PlayGateArea = "play-gate";
        private const string ShutdownArea = "shutdown";

        private const string Worked = "worked";
        private const string Failed = "failed";

        /// <summary>The end of the name of most screen types, which the word of a screen leaves out.</summary>
        private const string ScreenTypeEnd = "Screen";

        /// <summary>The start of the Gaming Runtime.</summary>
        public static void GamingRuntimeStarted(PlatformResult result, int code)
            => WriteResult(StartupArea, "gaming-runtime", result, code, null);

        public static void PackageIdentityChecked(PackageIdentityState state)
        {
            var outcome = state switch
            {
                PackageIdentityState.NotApplicable => "not-applicable",
                PackageIdentityState.Unavailable => "unavailable",
                PackageIdentityState.Present => "present",
                PackageIdentityState.Missing => "missing",
                _ => throw new ArgumentOutOfRangeException(nameof(state)),
            };
            OutcomeLog.Write(StartupArea, "package-identity", outcome);
        }

        public static void UnregisteredCopyNoticeShown(SystemWindow window)
        {
            var area = window switch
            {
                SystemWindow.ProfileCard => PlayerActionOutcomes.ProfileCardArea,
                SystemWindow.InviteWindow => InviteOutcomes.WindowArea,
                _ => throw new ArgumentOutOfRangeException(nameof(window)),
            };
            OutcomeLog.Write(area, "notice", "shown", OutcomeFact.Word("reason", "unregistered"));
        }

        /// <summary>The start of the PlayFab adapter and its sign-in.</summary>
        public static void PlayFabAdapterStarted(PlatformResult result, int code, string? kitError)
            => WriteResult(StartupArea, "playfab-adapter", result, code, kitError);

        /// <summary>
        /// Where the title check of the start-up found the game configuration:
        /// the place, never its path, or <c>missing</c> when no place holds the file.
        /// No line when the check read nothing, because the Gaming Runtime does not run.
        /// </summary>
        public static void GameConfigFound(GameConfigPlace place)
        {
            if (place == GameConfigPlace.NotRead)
            {
                return;
            }

            if (place == GameConfigPlace.None)
            {
                OutcomeLog.Write(StartupArea, "game-config", "missing");
                return;
            }

            OutcomeLog.Write(
                StartupArea,
                "game-config",
                "found",
                OutcomeFact.Word("place", OutcomeLog.WordOf(place.ToString())));
        }

        /// <summary>The title check of the start-up: what it compared, or which part failed, never a value.</summary>
        public static void TitleChecked(TitleCheckResult check)
        {
            if (check.Result.Succeeded)
            {
                OutcomeLog.Write(StartupArea, "title-check", Worked, ComparedParts());
                return;
            }

            OutcomeLog.Write(
                StartupArea,
                "title-check",
                Failed,
                FailureFacts(check.Result.Status, check.Part, check.Code, null, TimeSpan.Zero));
        }

        /// <summary>
        /// The player runs in batch mode: it shows no window,
        /// so it has no frame to capture. Written before the first screen.
        /// </summary>
        public static void BatchMode() => OutcomeLog.Write(StartupArea, "batch-mode", "on");


        /// <summary>The font check of the start-up, with its counts.</summary>
        public static void FontsChecked(FontCheckResult result)
        {
            if (result.Passed)
            {
                OutcomeLog.Write(
                    ScreenArea,
                    "fonts",
                    Worked,
                    OutcomeFact.Count("texts", result.Texts),
                    OutcomeFact.Count("missing-glyphs", 0));
                return;
            }

            OutcomeLog.Write(
                ScreenArea,
                "fonts",
                Failed,
                OutcomeFact.Count("texts", result.Texts),
                OutcomeFact.Count("missing-glyphs", result.MissingCharacters),
                OutcomeFact.Count("unchecked", result.UncheckedTexts));
        }

        /// <summary>A step of a sign-in began. The screen shows its words.</summary>
        public static void SignInStageBegun(SignInStage stage)
        {
            if (stage != SignInStage.None)
            {
                OutcomeLog.Write(SignInArea, "stage", "begun", OutcomeFact.Name("stage", stage.ToString()));
            }
        }

        /// <summary>
        /// A step of the online account's sign-in ended.
        /// A sign-in or a sign-out of a player who has no PlayFab sign-in adds <c>playfab=none</c>,
        /// an added XBOX user whose PlayFab sign-ins may make no PlayFab account adds
        /// <c>account-creation=off</c>, never the age group, and a PlayFab sign-in that the
        /// account skipped because the device was surely offline adds the device's connection.
        /// </summary>
        public static void AccountStepEnded(AccountStepEnd end)
        {
            var step = StepWord(end.Step);
            var outcome = OutcomeLog.WordOf(end.Outcome.ToString());

            if (end.Outcome == StepOutcome.Worked)
            {
                var facts = end.Step == AccountStep.TitleCheck
                    ? new[] { ComparedParts() }
                    : DurationFacts(end.Duration);
                facts = end.WithoutPlayFab ? Append(facts, OutcomeFact.Word("playfab", "none")) : facts;
                facts = end.WithoutAccountCreation ? Append(facts, OutcomeFact.Word("account-creation", "off")) : facts;
                OutcomeLog.Write(AccountArea, step, outcome, facts);
                return;
            }

            var status = end.Outcome == StepOutcome.Failed || end.Outcome == StepOutcome.Deferred
                ? end.Status
                : PlatformStatus.Ok;
            var failure = FailureFacts(status, end.Part, end.Code, end.KitError, end.Duration);
            OutcomeLog.Write(
                AccountArea,
                step,
                outcome,
                end.Connectivity == ConnectivityStatus.Unknown
                    ? failure
                    : Append(failure, OutcomeFact.Name("connectivity", end.Connectivity.ToString())));
        }

        /// <summary>
        /// The main menu has shown the player's name: how many characters it has,
        /// how many of them no font can draw, and how many the menu draws. Then the main menu itself.
        /// </summary>
        public static void MainMenuShown(
            GameFonts fonts,
            PlatformUser player,
            int drawnCharacters,
            (string Shown, string Glyphs) name)
        {
            var characters = OutcomeFact.Count("characters", ScreenText.CharacterCount(name.Shown));
            var missing = fonts.CountMissingGlyphs(name.Glyphs);
            var missingFact = missing < 0
                ? OutcomeFact.Word("missing-glyphs", "unknown")
                : OutcomeFact.Count("missing-glyphs", missing);
            OutcomeLog.Write(
                ScreenArea,
                "player-name",
                "shown",
                characters,
                missingFact,
                OutcomeFact.Count("drawn", drawnCharacters));
            OutcomeLog.Write(ScreenArea, "main-menu", "shown");
        }

        /// <summary>The main menu has shown the rows of Join Match.</summary>
        public static void JoinMatchRowsShown() => OutcomeLog.Write(ScreenArea, "join-match-menu", "shown");

        /// <summary>
        /// Another screen is on top, named by its type, such as <c>main-menu</c> for <c>MainMenuScreen</c>.
        /// </summary>
        public static void TopScreenShown(string screenType)
            => OutcomeLog.Write(ScreenArea, "top", "shown", OutcomeFact.Word("name", ScreenWord(screenType)));

        /// <summary>
        /// The control with the focus changed, or another screen is on top: the top screen,
        /// and the control's fixed name, such as <c>sign-in</c>, <c>accept</c> or <c>row-3</c>;
        /// <c>none</c> when nothing has the focus, and <c>unnamed</c> for a control with no fixed name.
        /// </summary>
        public static void FocusMoved(string screenType, FocusName item)
            => OutcomeLog.Write(
                ScreenArea,
                "focus",
                "moved",
                OutcomeFact.Word("name", ScreenWord(screenType)),
                OutcomeFact.Word("item", ItemWord(item)));

        /// <summary>The sign-in screen waits for the player: for any key, or for a choice of its rows.</summary>
        public static void SignInWaiting() => OutcomeLog.Write(ScreenArea, "sign-in", "waiting");

        /// <summary>
        /// The word of a screen's type, without the end <c>Screen</c> of its name, such as <c>acquire-user</c>.
        /// </summary>
        private static string ScreenWord(string screenType)
        {
            var name = screenType.Length > ScreenTypeEnd.Length
                && screenType.EndsWith(ScreenTypeEnd, StringComparison.Ordinal)
                ? screenType.Substring(0, screenType.Length - ScreenTypeEnd.Length)
                : screenType;
            return OutcomeLog.WordOf(name);
        }

        /// <summary>The word of a control's fixed name.</summary>
        private static string ItemWord(FocusName item)
        {
            if (item.Code is { } code)
            {
                return OutcomeLog.WordOf(code);
            }

            if (item.Place is { } place)
            {
                return OutcomeLog.Word(place + "-" + item.Number.ToString(CultureInfo.InvariantCulture));
            }

            return item.IsUnnamed ? "unnamed" : "none";
        }

        /// <summary>
        /// The play gate let a mode start, because the player's saves are ready. The mode starts right after this line.
        /// </summary>
        public static void PlayGatePassed(TextId mode)
            => OutcomeLog.Write(PlayGateArea, OutcomeLog.WordOf(mode.ToString()), "passed");

        /// <summary>The play gate did not start a mode, because the player's saves are not ready.</summary>
        public static void PlayGateRefused(TextId mode)
            => OutcomeLog.Write(
                PlayGateArea,
                OutcomeLog.WordOf(mode.ToString()),
                "refused",
                OutcomeFact.Word("reason", "saves-not-ready"));

        /// <summary>The end of the PlayFab adapter's shutdown, and, when the XBOX side stays open, why.</summary>
        public static void PlayFabAdapterShutdownEnded(PlayFabShutdown shutdown)
        {
            var outcome = OutcomeLog.WordOf(shutdown.Outcome.ToString());
            var duration = OutcomeFact.Milliseconds(shutdown.Duration);

            if (shutdown.KitError is null)
            {
                OutcomeLog.Write(ShutdownArea, "playfab-adapter", outcome, duration);
            }
            else
            {
                OutcomeLog.Write(
                    ShutdownArea,
                    "playfab-adapter",
                    outcome,
                    OutcomeFact.Name("kit", shutdown.KitError),
                    OutcomeFact.Code(shutdown.Code),
                    duration);
            }

            if (shutdown.LetsXboxSideStop)
            {
                return;
            }

            // The XBOX side stays open, and its lines say why. In the Editor, the end of the native work
            // stops it later; a Windows player ends its process at once after its end (KeptRuntimeExit).
            var reason = OutcomeFact.Word("reason", "playfab-adapter-" + outcome);
            OutcomeLog.Write(ShutdownArea, "xbox-user", "kept", reason);
            OutcomeLog.Write(ShutdownArea, "gaming-runtime", "kept", reason);
        }

        /// <summary>The XBOX user's handle closed, or no user was held.</summary>
        public static void XboxUserClosed(bool heldUser)
            => OutcomeLog.Write(ShutdownArea, "xbox-user", heldUser ? "closed" : "not-held");

        /// <summary>
        /// A stop of the Gaming Runtime: it stopped, it did not run,
        /// it waits because the runtime is still needed, or it stays open because of that.
        /// A stop that waits writes a second line when it stops, in the Editor possibly after Play Mode.
        /// </summary>
        public static void GamingRuntimeStopReported(RuntimeStop stop)
        {
            switch (stop.Outcome)
            {
                case RuntimeStopOutcome.Stopped:
                    OutcomeLog.Write(ShutdownArea, "gaming-runtime", "stopped");
                    return;

                case RuntimeStopOutcome.NotRunning:
                    OutcomeLog.Write(ShutdownArea, "gaming-runtime", "not-running");
                    return;

                case RuntimeStopOutcome.Waits:
                    OutcomeLog.Write(ShutdownArea, "gaming-runtime", "waits", NeedFacts(stop));
                    return;

                default:
                    OutcomeLog.Write(ShutdownArea, "gaming-runtime", "kept", NeedFacts(stop));
                    return;
            }
        }

        /// <summary>
        /// The start-up's end has run: everything that the game stops at
        /// its end has stopped, or stays open with a line that says why.
        /// </summary>
        public static void QuitDone(TimeSpan duration)
            => OutcomeLog.Write(ShutdownArea, "quit", "done", OutcomeFact.Milliseconds(duration));

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        /// <summary>
        /// Right after <see cref="QuitDone"/>, in a Windows player whose Gaming Runtime stays open, because its
        /// stop kept it open or the PlayFab adapter's shutdown kept the XBOX side open: the process ends at once now,
        /// with the exit code 0 (<see cref="KeptRuntimeExit"/>). When that end works, this is the last line of the log.
        /// </summary>
        public static void ProcessTerminating()
            => OutcomeLog.Write(
                ShutdownArea,
                "process",
                "terminating",
                OutcomeFact.Word("reason", "gaming-runtime-kept"));
#endif

        private static void WriteResult(string area, string step, PlatformResult result, int code, string? kitError)
        {
            if (result.Succeeded)
            {
                OutcomeLog.Write(area, step, Worked);
                return;
            }

            OutcomeLog.Write(
                area,
                step,
                Failed,
                FailureFacts(result.Status, TitleCheckPart.None, code, kitError, TimeSpan.Zero));
        }

        /// <summary>
        /// The word of a step of a sign-in in its lines. The words are part of what the docs promise, so they are
        /// written out here: the word of <c>PlayFabSignIn</c> is <c>playfab-sign-in</c>, as in the name PlayFab.
        /// </summary>
        private static string StepWord(AccountStep step) => step switch
        {
            AccountStep.TitleCheck => "title-check",
            AccountStep.XboxUser => "xbox-user",
            AccountStep.PlayFabSignIn => "playfab-sign-in",
            AccountStep.DisplayName => "display-name",
            AccountStep.SignIn => "sign-in",
            AccountStep.SignOut => "sign-out",
            AccountStep.Saves => "saves",
            AccountStep.XboxUserRemoval => "xbox-user-removal",
            AccountStep.Communications => "communications",
            _ => OutcomeLog.Invalid,
        };

        /// <summary>
        /// What a title check that passed has compared: <c>checked=title-sandbox</c> in
        /// the Editor and development builds, and <c>checked=title</c> in a release build,
        /// so that a release build's line never says that the sandbox matched.
        /// </summary>
        private static OutcomeFact ComparedParts()
            => OutcomeFact.Word("checked", TitleCheck.ComparesSandbox ? "title-sandbox" : "title");

        private static OutcomeFact[] DurationFacts(TimeSpan duration)
            => duration > TimeSpan.Zero ? new[] { OutcomeFact.Milliseconds(duration) } : Array.Empty<OutcomeFact>();

        /// <summary>
        /// The facts with one more fact at their end, so the facts that a line has always had keep their place.
        /// </summary>
        private static OutcomeFact[] Append(OutcomeFact[] facts, OutcomeFact last)
        {
            var longer = new OutcomeFact[facts.Length + 1];
            facts.CopyTo(longer, 0);
            longer[facts.Length] = last;
            return longer;
        }

        /// <summary>
        /// Why the Gaming Runtime is still needed: GDK calls of the game that have not called back,
        /// a runtime of the PlayFab adapter that still holds the process, or both. Then the number of those calls.
        /// </summary>
        private static OutcomeFact[] NeedFacts(RuntimeStop stop)
        {
            var reason = stop.RunningCalls > 0 && stop.PlayFabAdapterHoldsRuntime ? "gdk-calls-and-playfab-adapter"
                : stop.PlayFabAdapterHoldsRuntime ? "playfab-adapter"
                : "gdk-calls";
            return new[] { OutcomeFact.Word("reason", reason), OutcomeFact.Count("calls", stop.RunningCalls) };
        }

        /// <summary>
        /// The facts of a step that did not work, in a fixed order:
        /// the status, the part, the PlayFab adapter's code, the HRESULT, the time.
        /// </summary>
        private static OutcomeFact[] FailureFacts(
            PlatformStatus status,
            TitleCheckPart part,
            int code,
            string? kitError,
            TimeSpan duration)
        {
            var facts = new OutcomeFact[5];
            var count = 0;

            if (status != PlatformStatus.Ok)
            {
                facts[count++] = OutcomeFact.Status(status);
            }

            if (part != TitleCheckPart.None)
            {
                facts[count++] = OutcomeFact.Word("part", OutcomeLog.WordOf(part.ToString()));
            }

            if (kitError is not null)
            {
                facts[count++] = OutcomeFact.Name("kit", kitError);
            }

            if (code != 0 || kitError is not null)
            {
                facts[count++] = OutcomeFact.Code(code);
            }

            if (duration > TimeSpan.Zero)
            {
                facts[count++] = OutcomeFact.Milliseconds(duration);
            }

            Array.Resize(ref facts, count);
            return facts;
        }
    }
}
