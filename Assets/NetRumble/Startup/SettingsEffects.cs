// Applies the player's settings as they change: sound levels, full screen or window, control bindings, caption mode.
// Ported from Godot NetRumble player_profile.gd.
#nullable enable

using System;
using NetRumble.Game.Audio;
using NetRumble.Game.Input;
using NetRumble.Game.Profile;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// Applies the player's settings to the game at each change: the levels of the mix, full screen or a window, the
    /// bindings of the controls, and the caption mode of the voice chat.
    /// </summary>
    /// <remarks>
    /// <para>
    /// At start, a restored window gets a centred 16:9 size inside its display's work area only when its full frame
    /// does not fit and the command line did not set the size with -screen-width or -screen-height. A size from
    /// the command line is kept. A change of the setting that keeps the game in a window never resizes it. A switch
    /// from full screen to a window, by the setting or by Alt+Enter, returns to the chosen window size when it fits
    /// the work area, and does not move the window. Otherwise, it takes the centred 16:9 size. Full screen uses the
    /// display's native size. Unity handles Alt+Enter, and the window owner applies this rule after each external mode
    /// change without saving it to the profile. A console game fills the screen, so a console build never changes it.
    /// </para>
    /// <para>
    /// The bindings change only when the settings hold other overrides than the controls have. Overrides in another
    /// format give every control its default binding, and the log says so, without the text.
    /// </para>
    /// <para>
    /// The caption mode goes to the captions of the chat service only when it differs from the
    /// mode that they have, so the chat service asks Party again only at a change of the mode.
    /// </para>
    /// </remarks>
    internal sealed class SettingsEffects : IDisposable
    {
        private readonly PlayerSettings _settings;
        private readonly AudioMix _mix;
        private readonly ControlRemapping _remapping;
        private readonly ICaptionSource _captions;
        private readonly IMatchChat? _chat;

        // A console has no window to change.
        private readonly WindowDisplay? _window = DevicePlatform.IsConsole ? null : new WindowDisplay();
        private bool? _appliedFullscreen;

        /// <param name="settings">The settings, whose changes this class follows.</param>
        /// <param name="mix">The levels of the sound.</param>
        /// <param name="remapping">The controls that the player can change.</param>
        /// <param name="captions">The captions of the voice chat, which take the caption mode.</param>
        public SettingsEffects(
            PlayerSettings settings,
            AudioMix mix,
            ControlRemapping remapping,
            ICaptionSource captions,
            IMatchChat? chat)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _mix = mix ?? throw new ArgumentNullException(nameof(mix));
            _remapping = remapping ?? throw new ArgumentNullException(nameof(remapping));
            _captions = captions ?? throw new ArgumentNullException(nameof(captions));
            _chat = chat;
            _settings.Changed += Apply;
            ApplyVoiceVolume();
        }

        /// <summary>Stops following the settings, at the end of the game.</summary>
        public void Dispose() => _settings.Changed -= Apply;

        private static float VoiceGain(float level) => AudioMix.Loudness(level);

        private void ApplyVoiceVolume() => _chat?.SetVoiceRenderVolume(VoiceGain(_settings.VoiceChatVolume));

        private void Apply()
        {
            _mix.SetLevel(AudioBus.Master, _settings.MasterVolume);
            _mix.SetLevel(AudioBus.Music, _settings.MusicVolume);
            _mix.SetLevel(AudioBus.Effects, _settings.EffectsVolume);
            ApplyVoiceVolume();
            ApplyWindow();
            ApplyControls();
            ApplyCaptions();
        }

        private void ApplyWindow()
        {
            var fullscreen = _settings.Fullscreen;

            if (_window is null)
            {
                return;
            }

            if (_appliedFullscreen == fullscreen)
            {
                _window.RecordUnchangedSetting();
                return;
            }

            _appliedFullscreen = fullscreen;

            if (fullscreen)
            {
                _window.EnterFullscreen();
            }
            else
            {
                _window.EnterWindowed();
            }
        }

        internal void StepWindow() => _window?.Step();

        private sealed class WindowDisplay
        {
            private const int CentreWaitFrames = 5;
            private const double OutsideStillSeconds = 0.5;
            private const int OutsideRequestLimit = 3;
            private const int MinimisedPositionLimit = -16000;
            private readonly bool _canChangeWindow = !Application.isEditor && !Application.isBatchMode;
            private FullScreenMode _lastMode;
            private DisplayInfo _display;
            private Vector2Int _centreSize;
            private Vector2Int? _chosenSize;
            private Vector2Int _observedWindowSize;
            private Vector2Int _observedWindowPosition;
            private Vector2Int _observedDesktopSize;
            private Vector2Int _requestedWindowSize;
            private bool _hasWindowObservation;
            private bool _centrePending;
            private bool _windowSizeRequestPending;
            private bool _windowedFramePending;
            private bool _outsideRestorePending;
            private bool _outsideDecisionPending;
            private bool _outsideSizeChanged;
            private bool _outsidePositionChanged;
            private bool _outsideKeepPosition;
            private bool _outsideResolutionChanged;
            private bool _outsideCentrePending;
            private bool _outsideSettlePending;
            private bool _outsideRestoreStopped;
            private double _outsideStillSince;
            private int _outsideRequests;
            private bool _startSettlePending;
            private bool _startSizeFromCommandLine;
            private int _startFrame;
            private int _resizeFrame;
            private FullScreenMode? _requestedMode;

            internal WindowDisplay()
            {
                if (!_canChangeWindow)
                {
                    return;
                }

                _lastMode = UnityEngine.Screen.fullScreenMode;

                if (_lastMode != FullScreenMode.Windowed)
                {
                    return;
                }

                _startFrame = Time.frameCount;
                _startSizeFromCommandLine = SetsWindowSize(Environment.GetCommandLineArgs());
                ApplyStartRule();
                _startSettlePending = !_windowSizeRequestPending;
            }

            internal void EnterFullscreen()
            {
                if (!_canChangeWindow)
                {
                    return;
                }

                _centrePending = false;
                ResetOutsideRestore();

                var display = UnityEngine.Screen.mainWindowDisplayInfo;

                if (display.width > 0 && display.height > 0
                    && ((_requestedMode ?? UnityEngine.Screen.fullScreenMode) != FullScreenMode.FullScreenWindow
                        || UnityEngine.Screen.width != display.width || UnityEngine.Screen.height != display.height))
                {
                    RequestSize(display, display.width, display.height, FullScreenMode.FullScreenWindow);
                }
                else
                {
                    LogDecision(display, "fullscreen", "no-request");
                }
            }

            internal void EnterWindowed()
            {
                if (!_canChangeWindow)
                {
                    return;
                }

                if ((_requestedMode ?? UnityEngine.Screen.fullScreenMode) == FullScreenMode.Windowed)
                {
                    LogDecision(UnityEngine.Screen.mainWindowDisplayInfo, "windowed", "no-request");
                    return;
                }

                ReturnToWindow();
            }

            internal void RecordUnchangedSetting()
            {
                if (_canChangeWindow)
                {
                    LogDecision(UnityEngine.Screen.mainWindowDisplayInfo, "settings-unchanged", "no-request");
                }
            }

            internal void Step()
            {
                if (!_canChangeWindow)
                {
                    return;
                }

                var mode = UnityEngine.Screen.fullScreenMode;
                var ownRequest = false;

                if (mode == FullScreenMode.Windowed && IsWindowMinimized())
                {
                    _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                    return;
                }

                if (_outsideRestorePending)
                {
                    ObserveOutsideChange();
                }

                if (_requestedMode is { } requestedMode)
                {
                    if (Time.frameCount <= _resizeFrame)
                    {
                        return;
                    }

                    ownRequest = mode == requestedMode;
                    _requestedMode = null;
                }

                var changed = mode != _lastMode;
                _lastMode = mode;

                if (changed && !ownRequest)
                {
                    _centrePending = false;

                    if (mode == FullScreenMode.Windowed)
                    {
                        ReturnToWindow();
                    }
                    else if (mode == FullScreenMode.FullScreenWindow)
                    {
                        EnterFullscreen();
                    }

                    return;
                }

                if (_startSettlePending)
                {
                    if (mode != FullScreenMode.Windowed)
                    {
                        _startSettlePending = false;
                        return;
                    }

                    if (Time.frameCount - _startFrame < CentreWaitFrames)
                    {
                        return;
                    }

                    _startSettlePending = false;
                    ApplyStartRule();

                    if (!_windowSizeRequestPending)
                    {
                        CaptureObservation();
                    }

                    return;
                }

                if (_windowSizeRequestPending)
                {
                    if (Time.frameCount - _resizeFrame < CentreWaitFrames)
                    {
                        return;
                    }

                    _windowSizeRequestPending = false;
                    var windowedFramePending = _windowedFramePending;
                    _windowedFramePending = false;

                    if (mode == FullScreenMode.Windowed && windowedFramePending)
                    {
                        ReturnToWindow();

                        if (_windowSizeRequestPending)
                        {
                            return;
                        }
                    }

                    var currentSize = new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height);

                    if (mode == FullScreenMode.Windowed && _outsideRestorePending)
                    {
                        _outsideRestorePending = false;
                        _outsideCentrePending |= _centrePending;
                        _centrePending = false;
                        _outsidePositionChanged |= _outsideKeepPosition;
                        _outsideSizeChanged = true;
                        _outsideDecisionPending = true;
                        return;
                    }

                    if (mode == FullScreenMode.Windowed && currentSize != _requestedWindowSize)
                    {
                        LogDecision(UnityEngine.Screen.mainWindowDisplayInfo, "size-not-applied", "request-failed");
                        LogSizeRequestFailure(currentSize, _requestedWindowSize);
                    }

                    if (mode == FullScreenMode.Windowed)
                    {
                        if (_centrePending)
                        {
                            _centrePending = false;
                            CentreWindow(_display, currentSize);
                        }
                    }

                    _outsideRestorePending = false;
                    CaptureObservation();
                    return;
                }

                if (_centrePending)
                {
                    if (mode != FullScreenMode.Windowed)
                    {
                        _centrePending = false;
                        return;
                    }

                    var sizeMatches =
                        UnityEngine.Screen.width == _centreSize.x && UnityEngine.Screen.height == _centreSize.y;

                    if (!sizeMatches && Time.frameCount - _resizeFrame < CentreWaitFrames)
                    {
                        return;
                    }

                    _centrePending = false;
                    CentreWindow(_display, new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height));
                    return;
                }

                if (mode == FullScreenMode.Windowed)
                {
                    CheckForOutsideChange();
                }
            }

            private static bool SetsWindowSize(string[] arguments)
            {
                foreach (var argument in arguments)
                {
                    if (string.Equals(argument, "-screen-width", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(argument, "-screen-height", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }

            private bool RememberChosenSize()
            {
                var size = new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height);

                if (size.x < 1 || size.y < 1)
                {
                    LogDecision(UnityEngine.Screen.mainWindowDisplayInfo, "invalid-chosen-size", "request-failed");
                    return false;
                }

                _chosenSize = size;
                return true;
            }

            private void ApplyStartRule()
            {
                if (_startSizeFromCommandLine)
                {
                    if (!RememberChosenSize())
                    {
                        return;
                    }

                    _display = UnityEngine.Screen.mainWindowDisplayInfo;
                    LogDecision(_display, "command-line", "no-request");
                    return;
                }

                FitOversized();
            }

            private void FitOversized()
            {
                var display = UnityEngine.Screen.mainWindowDisplayInfo;
                _display = display;
                if (!RememberChosenSize() || !TryGetTargetSize(display, out var targetSize, out var needsFit))
                {
                    return;
                }

                if (!needsFit)
                {
                    LogDecision(display, "start-fit", "no-request");
                    return;
                }

                RequestFitted(display, targetSize);
            }

            private void ReturnToWindow()
            {
                ResetOutsideRestore();
                var display = UnityEngine.Screen.mainWindowDisplayInfo;
                _display = display;
                if (UnityEngine.Screen.fullScreenMode != FullScreenMode.Windowed)
                {
                    var transitionSize = _chosenSize ?? FittedSize(display, Vector2Int.zero);

                    if (transitionSize.x < 1 || transitionSize.y < 1)
                    {
                        LogDecision(display, "invalid-transition-size", "request-failed");
                        return;
                    }

                    RequestSize(display, transitionSize.x, transitionSize.y, FullScreenMode.Windowed);
                    return;
                }

                if (!TryGetTargetSize(display, out var targetSize, out var needsFit))
                {
                    return;
                }

                _chosenSize ??= targetSize;

                if (UnityEngine.Screen.width == targetSize.x && UnityEngine.Screen.height == targetSize.y
                    && (_requestedMode is null || _requestedMode == FullScreenMode.Windowed))
                {
                    _centrePending = false;

                    if (needsFit)
                    {
                        CentreWindow(display, targetSize);
                    }
                    else
                    {
                        LogDecision(display, "windowed-fit", "no-request");
                    }

                    return;
                }

                if (!needsFit)
                {
                    _centrePending = false;
                    RequestSize(display, targetSize.x, targetSize.y, FullScreenMode.Windowed);
                    return;
                }

                RequestFitted(display, targetSize);
            }

            private bool TryGetTargetSize(DisplayInfo display, out Vector2Int size, out bool needsFit)
            {
                size = default;
                needsFit = false;

                if (!TryGetFrameExtra(display, out var frameExtra))
                {
                    return false;
                }

                needsFit = _chosenSize is not { } chosenSize || !FitsWorkArea(chosenSize, display, frameExtra);
                size = needsFit ? FittedSize(display, frameExtra) : _chosenSize!.Value;

                if (size.x < 1 || size.y < 1)
                {
                    LogDecision(display, "invalid-fit", "request-failed");
                    return false;
                }

                return true;
            }

            private static bool FitsWorkArea(Vector2Int size, DisplayInfo display, Vector2Int frameExtra)
                => size.x > 0 && size.y > 0
                    && (long)size.x + frameExtra.x <= display.workArea.width
                    && (long)size.y + frameExtra.y <= display.workArea.height;

            private void RequestFitted(DisplayInfo display, Vector2Int size)
            {
                _display = display;
                _centreSize = size;
                _centrePending = true;
                RequestSize(display, _centreSize.x, _centreSize.y, FullScreenMode.Windowed);
            }

            private static Vector2Int FittedSize(DisplayInfo display, Vector2Int frameExtra)
            {
                var area = display.workArea;

                if (area.width < 1 || area.height < 1)
                {
                    return default;
                }

                var smallerDimension = Math.Min(area.width, area.height);
                var margin = Math.Min(Math.Max(64, smallerDimension / 20), smallerDimension / 4);
                var units = Math.Min(
                    (area.width - 2L * margin - frameExtra.x) / 16,
                    (area.height - 2L * margin - frameExtra.y) / 9);
                return units > 0 ? new Vector2Int((int)(units * 16), (int)(units * 9)) : default;
            }

            private void ResetOutsideRestore()
            {
                _outsideRestorePending = false;
                _outsideDecisionPending = false;
                _outsideSizeChanged = false;
                _outsidePositionChanged = false;
                _outsideKeepPosition = false;
                _outsideResolutionChanged = false;
                _outsideCentrePending = false;
                _outsideSettlePending = false;
                _outsideRestoreStopped = false;
                _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                _outsideRequests = 0;
            }

            private static bool IsWindowMinimized()
            {
                var position = UnityEngine.Screen.mainWindowPosition;
                return position.x <= MinimisedPositionLimit || position.y <= MinimisedPositionLimit;
            }

            private void BeginOutsideSettle()
            {
                _outsideSettlePending = true;
                _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                CaptureObservation();
            }

            private void LogSizeRequestFailure(Vector2Int currentSize, Vector2Int requestedSize)
            {
                OutcomeLog.Write("window", "size", "request-failed",
                    OutcomeFact.Count("width", requestedSize.x),
                    OutcomeFact.Count("height", requestedSize.y),
                    OutcomeFact.Count("actual-width", currentSize.x),
                    OutcomeFact.Count("actual-height", currentSize.y));
            }

            private bool ObserveOutsideChange()
            {
                var currentSize = new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height);
                var currentPosition = UnityEngine.Screen.mainWindowPosition;
                var resolution = UnityEngine.Screen.currentResolution;
                var desktopSize = new Vector2Int(resolution.width, resolution.height);

                if (!_hasWindowObservation)
                {
                    CaptureObservation();
                    return false;
                }

                var sizeChanged = currentSize != _observedWindowSize;
                var positionChanged = currentPosition != _observedWindowPosition;
                var resolutionChanged = desktopSize != _observedDesktopSize;
                _observedWindowSize = currentSize;
                _observedWindowPosition = currentPosition;
                _observedDesktopSize = desktopSize;

                if (!sizeChanged && !positionChanged && !resolutionChanged)
                {
                    return false;
                }

                _outsideSizeChanged |= sizeChanged;
                _outsidePositionChanged |= positionChanged;
                _outsideResolutionChanged |= resolutionChanged;
                _outsideDecisionPending = true;
                _outsideStillSince = Time.realtimeSinceStartupAsDouble;

                if (!_outsideSettlePending)
                {
                    _outsideRequests = 0;
                    _outsideRestoreStopped = false;
                }

                return true;
            }

            private void CheckForOutsideChange()
            {
                if (ObserveOutsideChange()
                    || Time.realtimeSinceStartupAsDouble - _outsideStillSince < OutsideStillSeconds)
                {
                    return;
                }

                _outsideSettlePending = false;

                if (!_outsideDecisionPending)
                {
                    return;
                }

                var currentSize = _observedWindowSize;
                _outsideDecisionPending = false;
                var display = UnityEngine.Screen.mainWindowDisplayInfo;
                var displayChanged = !SameDisplay(display, _display);
                _display = display;

                if (!TryGetTargetSize(display, out var targetSize, out var needsFit))
                {
                    _outsideSizeChanged = false;
                    _outsideResolutionChanged = false;
                    _outsidePositionChanged = false;
                    _outsideCentrePending = false;
                    return;
                }

                var shouldRestore = _outsideSizeChanged || _outsideResolutionChanged || displayChanged
                    || (_chosenSize is { } chosenSize && currentSize != chosenSize && currentSize != targetSize);
                _outsideSizeChanged = false;
                _outsideResolutionChanged = false;
                _outsideKeepPosition = _outsidePositionChanged;
                _outsidePositionChanged = false;

                if (_outsideRestoreStopped)
                {
                    LogDecision(display, "outside-stopped", "no-request");
                    return;
                }

                if (_outsideCentrePending)
                {
                    if (currentSize == targetSize)
                    {
                        _outsideCentrePending = false;
                        CentreOutsideWindow(display, currentSize);
                        return;
                    }
                }

                if (shouldRestore)
                {
                    RestoreWindowSize(display, targetSize, needsFit);
                }
                else
                {
                    LogDecision(display, "outside-unchanged", "no-request");
                }
            }

            private void RestoreWindowSize(DisplayInfo display, Vector2Int targetSize, bool needsFit)
            {
                var currentSize = _observedWindowSize;
                var currentPosition = _observedWindowPosition;

                if (IsWindowMinimized())
                {
                    _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                    LogDecision(display, "restore-minimised", "no-request");
                    return;
                }

                if (_chosenSize is null)
                {
                    LogDecision(display, "no-chosen-size", "no-request");
                    return;
                }

                if (currentSize != targetSize)
                {
                    if (StopOutsideRequest(currentSize, targetSize))
                    {
                        LogDecision(display, "request-limit", "request-failed");
                        return;
                    }

                    if (needsFit)
                    {
                        RequestFitted(display, targetSize);
                    }
                    else
                    {
                        RequestSize(display, targetSize.x, targetSize.y, FullScreenMode.Windowed);
                    }

                    ArmOutsideRestore(currentSize, targetSize, needsFit ? "fitted" : "remembered");
                    return;
                }

                if (!_outsideKeepPosition)
                {
                    CentreIfOutside(display, currentSize, currentPosition);
                }
                else
                {
                    LogDecision(display, "keep-position", "no-request");
                }
            }

            private bool StopOutsideRequest(Vector2Int currentSize, Vector2Int requestedSize)
            {
                if (_outsideRequests < OutsideRequestLimit)
                {
                    return false;
                }

                LogSizeRequestFailure(currentSize, requestedSize);
                _outsideRestoreStopped = true;
                _outsideCentrePending = false;
                return true;
            }

            private void ArmOutsideRestore(Vector2Int previousSize, Vector2Int requestedSize, string reason)
            {
                _outsideRestorePending = true;
                _outsideRequests++;
                BeginOutsideSettle();
                OutcomeLog.Write("window", "size", "restore-requested",
                    OutcomeFact.Count("from-width", previousSize.x),
                    OutcomeFact.Count("from-height", previousSize.y),
                    OutcomeFact.Count("width", requestedSize.x),
                    OutcomeFact.Count("height", requestedSize.y),
                    OutcomeFact.Name("reason", reason));
            }

            private void CentreIfOutside(DisplayInfo display, Vector2Int size, Vector2Int position)
            {
                if (IsWindowMinimized())
                {
                    _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                    LogDecision(display, "centre-minimised", "no-request");
                    return;
                }

                var area = display.workArea;

                if (!TryGetFrameExtra(display, out var frameExtra))
                {
                    return;
                }

                if (position.x >= area.x && position.y >= area.y
                    && (long)position.x + size.x + frameExtra.x <= (long)area.x + area.width
                    && (long)position.y + size.y + frameExtra.y <= (long)area.y + area.height)
                {
                    LogDecision(display, "frame-inside", "no-request");
                    return;
                }

                CentreOutsideWindow(display, size);
            }

            private void CentreOutsideWindow(DisplayInfo display, Vector2Int size)
            {
                if (IsWindowMinimized())
                {
                    _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                    LogDecision(display, "centre-minimised", "no-request");
                    return;
                }

                BeginOutsideSettle();
                CentreWindow(display, size);
            }

            private void CentreWindow(DisplayInfo display, Vector2Int size)
            {
                if (IsWindowMinimized())
                {
                    _outsideStillSince = Time.realtimeSinceStartupAsDouble;
                    LogDecision(display, "centre-minimised", "no-request");
                    return;
                }

                var area = display.workArea;

                if (!TryGetFrameExtra(display, out var frameExtra))
                {
                    return;
                }

                if (!FitsWorkArea(size, display, frameExtra))
                {
                    LogDecision(display, "frame-too-large", "request-failed");
                    return;
                }

                var position = new Vector2Int(
                    (int)((long)area.x + (area.width - (long)size.x - frameExtra.x) / 2),
                    (int)((long)area.y + (area.height - (long)size.y - frameExtra.y) / 2));
                LogDecision(display, "centre", "move-requested");
                UnityEngine.Screen.MoveMainWindowTo(display, position);
                OutcomeLog.Write("window", "position", "centred",
                    OutcomeFact.Count("x", position.x),
                    OutcomeFact.Count("y", position.y));
            }

            private void RequestSize(DisplayInfo display, int width, int height, FullScreenMode mode)
            {
                LogDecision(display, "size", "size-requested");
                _requestedMode = mode;
                _resizeFrame = Time.frameCount;
                _windowSizeRequestPending = mode == FullScreenMode.Windowed;
                _windowedFramePending = mode == FullScreenMode.Windowed
                    && UnityEngine.Screen.fullScreenMode != FullScreenMode.Windowed;
                _outsideRestorePending = false;

                if (mode == FullScreenMode.Windowed)
                {
                    _requestedWindowSize = new Vector2Int(width, height);
                }

                UnityEngine.Screen.SetResolution(width, height, mode);
                OutcomeLog.Write("window", "size", "requested",
                    OutcomeFact.Count("width", width),
                    OutcomeFact.Count("height", height),
                    OutcomeFact.Name("mode", mode.ToString()));
            }

            private static void LogDecision(DisplayInfo display, string reason, string result)
            {
                var area = display.workArea;
                var frameState = ReadWindowFrame(out _, out var frame);
                OutcomeLog.Write("window", "decision", result,
                    OutcomeFact.Word("reason", reason),
                    OutcomeFact.Count("frame", Time.frameCount),
                    OutcomeFact.Count("monitor-width", display.width),
                    OutcomeFact.Count("monitor-height", display.height),
                    OutcomeFact.Count("work-x", area.x),
                    OutcomeFact.Count("work-y", area.y),
                    OutcomeFact.Count("work-width", area.width),
                    OutcomeFact.Count("work-height", area.height),
                    OutcomeFact.Count("client-width", UnityEngine.Screen.width),
                    OutcomeFact.Count("client-height", UnityEngine.Screen.height),
                    OutcomeFact.Word(
                        "frame-state",
                        frameState == "read" || frameState == "not-windows" ? frameState : "unavailable"),
                    OutcomeFact.Count("frame-x", frame.Left),
                    OutcomeFact.Count("frame-y", frame.Top),
                    OutcomeFact.Number("frame-width", (long)frame.Right - frame.Left),
                    OutcomeFact.Number("frame-height", (long)frame.Bottom - frame.Top));
            }

            private static string ReadWindowFrame(out IntPtr window, out WindowFrame frame)
            {
                window = IntPtr.Zero;
                frame = default;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                window = GetActiveWindow();

                if (window == IntPtr.Zero)
                {
                    return "no-active-window";
                }

                if (IsIconic(window))
                {
                    return "minimised";
                }

                if (!GetWindowRect(window, out frame))
                {
                    frame = default;
                    return "frame-read";
                }

                if (!TryGetRectangleSize(frame, out _))
                {
                    frame = default;
                    return "invalid-frame";
                }

                return "read";
#else
                return "not-windows";
#endif
            }

            private static bool TryGetRectangleSize(WindowFrame rectangle, out Vector2Int size)
            {
                var width = (long)rectangle.Right - rectangle.Left;
                var height = (long)rectangle.Bottom - rectangle.Top;
                size = default;

                if (width < 1 || height < 1 || width > int.MaxValue || height > int.MaxValue)
                {
                    return false;
                }

                size = new Vector2Int((int)width, (int)height);
                return true;
            }

            private static bool TryGetFrameExtra(DisplayInfo display, out Vector2Int frameExtra)
            {
                frameExtra = default;

                if (display.workArea.width < 1 || display.workArea.height < 1
                    || (long)display.workArea.x + display.workArea.width > int.MaxValue
                    || (long)display.workArea.y + display.workArea.height > int.MaxValue)
                {
                    LogDecision(display, "invalid-work-area", "request-failed");
                    return false;
                }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                var state = ReadWindowFrame(out var window, out var frame);

                if (state == "read")
                {
                    if (UnityEngine.Screen.fullScreenMode != FullScreenMode.Windowed)
                    {
                        state = "not-windowed";
                    }
                    else if (!GetClientRect(window, out var client))
                    {
                        state = "client-read";
                    }
                    else if (!TryGetRectangleSize(client, out var clientSize))
                    {
                        state = "invalid-client";
                    }
                    else
                    {
                        TryGetRectangleSize(frame, out var frameSize);

                        if (frameSize.x >= clientSize.x && frameSize.y >= clientSize.y)
                        {
                            frameExtra = frameSize - clientSize;
                            return true;
                        }

                        state = "invalid-frame-extra";
                    }
                }

                LogDecision(display, "geometry-unavailable", "request-failed");
                OutcomeLog.Write("window", "geometry", "failed", OutcomeFact.Word("reason", state));
                return false;
#else
                return true;
#endif
            }

            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct WindowFrame
            {
                internal int Left;
                internal int Top;
                internal int Right;
                internal int Bottom;
            }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern IntPtr GetActiveWindow();

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            private static extern bool GetWindowRect(IntPtr window, out WindowFrame frame);

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            private static extern bool GetClientRect(IntPtr window, out WindowFrame client);

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            private static extern bool IsIconic(IntPtr window);
#endif

            private void CaptureObservation()
            {
                var resolution = UnityEngine.Screen.currentResolution;
                _observedWindowSize = new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height);
                _observedWindowPosition = UnityEngine.Screen.mainWindowPosition;
                _observedDesktopSize = new Vector2Int(resolution.width, resolution.height);
                _hasWindowObservation = true;
            }

            private static bool SameDisplay(DisplayInfo left, DisplayInfo right)
            {
                var leftArea = left.workArea;
                var rightArea = right.workArea;
                return string.Equals(left.name, right.name, StringComparison.Ordinal)
                    && left.width == right.width
                    && left.height == right.height
                    && leftArea.x == rightArea.x
                    && leftArea.y == rightArea.y
                    && leftArea.width == rightArea.width
                    && leftArea.height == rightArea.height;
            }
        }

        private void ApplyControls()
        {
            var overrides = _settings.ControlBindings;

            if (overrides == _remapping.SaveOverrides())
            {
                return;
            }

            if (!_remapping.LoadOverrides(overrides))
            {
                Debug.LogWarning(
                    "NetRumble settings: the saved bindings are invalid or use the fixed Options controls, "
                        + "so every control has its default binding.");
            }
        }

        private void ApplyCaptions()
        {
            var mode = _settings.CaptionMode;

            if (_captions.Mode != mode)
            {
                _captions.SetMode(mode);
            }
        }
    }
}
