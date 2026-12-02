// The match HUD: score, time left, countdown or load line, weapon line, buff timers, and hull and shield bars.
// Ported from Godot NetRumble gameplay_screen.gd, gameplay_screen.tscn and netrumble.tres.
// The places of the score, the clock, the weapon line,
// the buff timers and the bars are MonoGame NetRumble's: UI/Screens/GameplayScreen.cs:802-932.
#nullable enable

using System;
using System.Globalization;
using System.Text;
using NetRumble.Core;
using NetRumble.Core.Objects;
using NetRumble.Core.Tuning;
using NetRumble.Game.Gameplay;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>
    /// The HUD of one match: the local player's score, the time left, the countdown or the line while the players load,
    /// the weapon line, the timers of the buffs that run, and the hull and shield bars.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The HUD reads the match once a frame, and makes a text only when the value that it shows changes. It makes the
    /// texts of the clock once, one for each second of the match, when it starts.
    /// </para>
    /// <para>
    /// The places and the sizes are MonoGame's, in the 1920 by 1080 design frame. The hull bar is full at the ship's
    /// standard hull. The shield bar is full at the ship's current maximum, as in MonoGame, so an overshield shows as a
    /// bar that is not full.
    /// </para>
    /// </remarks>
    internal sealed class MatchHud : IDisposable
    {
        private static readonly DesignBox ScoreBox = new DesignBox(1480f, 40f, 1880f, 88f);
        private static readonly DesignBox ClockBox = new DesignBox(800f, 40f, 1120f, 100f);
        private static readonly DesignBox CentreBox = new DesignBox(560f, 380f, 1360f, 700f);

        // MonoGame places these three up from 40 design pixels above the bottom of the frame.
        private static readonly DesignBox BuffBox = new DesignBox(40f, 858f, 1040f, 890f);
        private static readonly DesignBox WeaponBox = new DesignBox(40f, 910f, 460f, 942f);
        private static readonly DesignBox HullBox = new DesignBox(40f, 950f, 440f, 976f);
        private static readonly DesignBox ShieldBox = new DesignBox(40f, 984f, 440f, 1004f);

        // MonoGame puts 18 design pixels between two buff timers.
        private const string BuffGap = "<space=18>";

        private static readonly BuffType[] AllBuffs = (BuffType[])Enum.GetValues(typeof(BuffType));

        private readonly ScreenText _text;
        private readonly MatchSession _match;
        private readonly TextMeshProUGUI _score;
        private readonly TextMeshProUGUI _clock;
        private readonly TextMeshProUGUI _centre;
        private readonly TextMeshProUGUI _weapon;
        private readonly TextMeshProUGUI _buffs;
        private readonly RectTransform _hullFill;
        private readonly RectTransform _shieldFill;
        private readonly string[] _clockTexts;
        private readonly string[] _buffNames = new string[AllBuffs.Length];
        private readonly string _noWeapon;
        private readonly StringBuilder _buffLine = new StringBuilder(128);
        private readonly int[] _buffOrder = new int[AllBuffs.Length];
        private readonly float[] _buffRemaining = new float[AllBuffs.Length];
        private readonly int[] _buffSeconds = new int[AllBuffs.Length];
        private readonly int[] _shownBuffOrder = new int[AllBuffs.Length];
        private readonly int[] _shownBuffSeconds = new int[AllBuffs.Length];

        private int _countdown;
        private int _shownScore = int.MinValue;
        private int _shownSecond = -1;
        private CentreLine _shownCentre = CentreLine.Nothing;
        private int _shownCentreFirst;
        private int _shownCentreSecond;
        private bool _weaponShown;
        private bool _shownShip;
        private WeaponType _shownWeapon;
        private int _shownAmmo;
        private int _shownBuffCount;
        private float _shownHull = -1f;
        private float _shownShield = -1f;

        /// <summary>
        /// Builds the HUD of <paramref name="match"/> under <paramref name="parent"/>, which fills the canvas.
        /// </summary>
        public MatchHud(RectTransform parent, ScreenText text, MatchSession match)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            _text = text ?? throw new ArgumentNullException(nameof(text));
            _match = match ?? throw new ArgumentNullException(nameof(match));

            _score = Label(parent, "Score", ScoreBox, TextStyles.HudScore, TextAlignmentOptions.Right);
            _clock = Label(parent, "Clock", ClockBox, TextStyles.HudClock, TextAlignmentOptions.Center);
            _clock.color = ScreenColours.Accent;
            _centre = Label(parent, "Countdown", CentreBox, TextStyles.HudCountdown, TextAlignmentOptions.Center);
            _weapon = Label(parent, "Weapon", WeaponBox, TextStyles.HudWeapon, TextAlignmentOptions.Left);
            _buffs = Label(parent, "Buffs", BuffBox, TextStyles.Fine, TextAlignmentOptions.Left);
            _buffs.color = ScreenColours.Accent;
            _buffs.richText = true;
            _hullFill = Bar(parent, "Hull", HullBox, ScreenColours.HudHealth);
            _shieldFill = Bar(parent, "Shield", ShieldBox, ScreenColours.HudShield);

            _clockTexts = ClockTexts(match.Director.GameMode.TimeLimit);
            _noWeapon = text.Words(TextId.HudNoWeapon);
            NameBuffs();

            match.Director.CountdownChanged += OnCountdownChanged;
        }

        private enum CentreLine : byte
        {
            Nothing,
            Waiting,
            Countdown,
        }

        /// <summary>Shows the match as it is now. Call it once a frame, after the match has moved.</summary>
        public void Refresh()
        {
            ShowScore();
            ShowClock();
            ShowCentre();

            var ship = _match.World.LocalShip is { IsActive: true } active ? active : null;
            ShowWeapon(ship);
            ShowBuffs(ship);
            ShowBars(ship);
        }

        /// <summary>Stops following the match.</summary>
        public void Dispose() => _match.Director.CountdownChanged -= OnCountdownChanged;

        private static float Fraction(float value, float maximum) => maximum > 0f ? Mathf.Clamp01(value / maximum) : 0f;

        private static RectTransform Bar(RectTransform parent, string name, DesignBox box, Color fillColour)
        {
            var bar = ScreenShapes.Child(parent, name);
            box.Place(bar);

            var background = bar.gameObject.AddComponent<Image>();
            background.color = ScreenColours.HudBarBackground;
            background.raycastTarget = false;

            // The fill grows from the left: its right edge sits at the shown part of the bar.
            var fill = ScreenShapes.Child(bar, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;

            var image = fill.gameObject.AddComponent<Image>();
            image.color = fillColour;
            image.raycastTarget = false;
            return fill;
        }

        private TextMeshProUGUI Label(
            RectTransform parent,
            string name,
            DesignBox box,
            TextStyle style,
            TextAlignmentOptions alignment)
        {
            var label = _text.Label(parent, name, string.Empty, style);
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.richText = false;
            box.Place(label.rectTransform);
            return label;
        }

        private string[] ClockTexts(float timeLimit)
        {
            var seconds = Math.Max(0, (int)MathF.Ceiling(timeLimit));
            var texts = new string[seconds + 1];

            for (var second = 0; second <= seconds; second++)
            {
                texts[second] = ClockText(second);
            }

            return texts;
        }

        private string ClockText(int second)
            => _text.Words(
                TextId.HudClock,
                TextArgument.Number("minutes", second / 60),
                TextArgument.Text("seconds", (second % 60).ToString("00", CultureInfo.InvariantCulture)));

        private void NameBuffs()
        {
            for (var index = 0; index < AllBuffs.Length; index++)
            {
                _buffNames[index] = _text.Words(WeaponWords.Of(AllBuffs[index]));
            }
        }

        private void OnCountdownChanged(int secondsRemaining) => _countdown = secondsRemaining;

        private void ShowScore()
        {
            var local = _match.Network.LocalPlayer;
            var score = local != null ? local.Score : 0;

            if (score == _shownScore)
            {
                return;
            }

            _shownScore = score;
            _score.text = _text.Words(TextId.HudScore, TextArgument.Number("score", score));
        }

        private void ShowClock()
        {
            var second = Math.Max(0, (int)_match.Director.TimeRemaining);

            if (second == _shownSecond)
            {
                return;
            }

            _shownSecond = second;
            _clock.text = second < _clockTexts.Length ? _clockTexts[second] : ClockText(second);
        }

        /// <summary>
        /// The line in the middle: how many players have loaded while they load, the seconds before the start while the
        /// match counts down, and nothing once it runs.
        /// </summary>
        private void ShowCentre()
        {
            var state = _match.Director.MatchState;

            if (state == MatchState.Loading || state == MatchState.PlayersJoining)
            {
                CountPlayers(out var loaded, out var total);

                if (loaded < total)
                {
                    ShowCentre(CentreLine.Waiting, loaded, total);
                    return;
                }
            }
            else if (state == MatchState.Starting && _countdown > 0)
            {
                ShowCentre(CentreLine.Countdown, _countdown, 0);
                return;
            }

            ShowCentre(CentreLine.Nothing, 0, 0);
        }

        private void ShowCentre(CentreLine line, int first, int second)
        {
            if (line == _shownCentre && first == _shownCentreFirst && second == _shownCentreSecond)
            {
                return;
            }

            _shownCentre = line;
            _shownCentreFirst = first;
            _shownCentreSecond = second;

            switch (line)
            {
                case CentreLine.Waiting:
                    _centre.fontSize = TextStyles.HudWaiting.Size;
                    _centre.text = _text.Words(
                        TextId.HudWaitingForPlayers,
                        TextArgument.Number("loaded", first),
                        TextArgument.Number("total", second));
                    break;
                case CentreLine.Countdown:
                    _centre.fontSize = TextStyles.HudCountdown.Size;
                    _centre.text = _text.Words(TextId.WholeNumber, TextArgument.Number("number", first));
                    break;
                default:
                    _centre.text = string.Empty;
                    break;
            }
        }

        private void CountPlayers(out int loaded, out int total)
        {
            loaded = 0;
            total = 0;

            foreach (var player in _match.Network.Players)
            {
                total++;

                if (player.InGame)
                {
                    loaded++;
                }
            }
        }

        private void ShowWeapon(Ship? ship)
        {
            var hasShip = ship != null;
            var weapon = ship != null ? ship.PrimaryWeapon : WeaponType.Laser;
            var ammo = ship != null ? ship.WeaponAmmo : 0;

            if (_weaponShown
                && hasShip == _shownShip
                && weapon == _shownWeapon
                && ammo == _shownAmmo)
            {
                return;
            }

            _weaponShown = true;
            _shownShip = hasShip;
            _shownWeapon = weapon;
            _shownAmmo = ammo;
            _weapon.text = hasShip ? WeaponLine(weapon, ammo) : _noWeapon;
        }

        private string WeaponLine(WeaponType weapon, int ammo)
        {
            var words = _text.Words(WeaponWords.Of(weapon));

            // The ammunition shows only for the weapons that run out: the first four never do.
            if (ammo >= 0)
            {
                words = _text.Words(
                    TextId.HudWeaponAmmo,
                    TextArgument.Text("weapon", words),
                    TextArgument.Number("ammo", ammo));
            }

            return _text.Words(TextId.HudWeapon, TextArgument.Text("weapon", words));
        }

        /// <summary>
        /// The line of the buffs that run on the ship, each with its whole seconds left, the longest first, as MonoGame
        /// draws it. The line changes only when a buff starts, ends, or passes a whole second.
        /// </summary>
        private void ShowBuffs(Ship? ship)
        {
            var count = ship != null ? SortBuffs(ship) : 0;

            if (count == _shownBuffCount && SameBuffs(count))
            {
                return;
            }

            _shownBuffCount = count;
            Array.Copy(_buffOrder, _shownBuffOrder, count);
            Array.Copy(_buffSeconds, _shownBuffSeconds, count);
            _buffs.text = count > 0 ? BuffLine(count) : string.Empty;
        }

        /// <summary>
        /// Puts the buffs that run into <see cref="_buffOrder"/>, the longest first, and returns how many run.
        /// </summary>
        private int SortBuffs(Ship ship)
        {
            var count = 0;

            for (var index = 0; index < AllBuffs.Length; index++)
            {
                if (!ship.Buffs.TryGetValue(AllBuffs[index], out var remaining))
                {
                    continue;
                }

                // An insertion sort: there are few buffs, and it makes no garbage.
                var at = count++;

                while (at > 0 && _buffRemaining[at - 1] < remaining)
                {
                    _buffOrder[at] = _buffOrder[at - 1];
                    _buffRemaining[at] = _buffRemaining[at - 1];
                    at--;
                }

                _buffOrder[at] = index;
                _buffRemaining[at] = remaining;
            }

            for (var at = 0; at < count; at++)
            {
                _buffSeconds[at] = (int)MathF.Ceiling(_buffRemaining[at]);
            }

            return count;
        }

        private bool SameBuffs(int count)
        {
            for (var at = 0; at < count; at++)
            {
                if (_buffOrder[at] != _shownBuffOrder[at] || _buffSeconds[at] != _shownBuffSeconds[at])
                {
                    return false;
                }
            }

            return true;
        }

        private string BuffLine(int count)
        {
            _buffLine.Clear();

            for (var at = 0; at < count; at++)
            {
                if (at > 0)
                {
                    _buffLine.Append(BuffGap);
                }

                _buffLine.Append(PromptIcons.Plain(_text.Words(
                    TextId.HudBuffTimer,
                    TextArgument.Text("buff", _buffNames[_buffOrder[at]]),
                    TextArgument.Number("seconds", _buffSeconds[at]))));
            }

            return _buffLine.ToString();
        }

        private void ShowBars(Ship? ship)
        {
            var hull = ship != null ? Fraction(ship.Health, TuningLibrary.Ship.HealthMax) : 0f;
            var shield = ship != null ? Fraction(ship.Shield, ship.ShieldMaximum) : 0f;

            if (hull != _shownHull)
            {
                _shownHull = hull;
                _hullFill.anchorMax = new Vector2(hull, 1f);
            }

            if (shield != _shownShield)
            {
                _shownShield = shield;
                _shieldFill.anchorMax = new Vector2(shield, 1f);
            }
        }
    }
}
