// The 10 achievements of NetRumble, with the IDs that the title publishes.
// Ported from Godot NetRumble achievement_service.gd.
#nullable enable

namespace NetRumble.Game.Profile
{
    /// <summary>
    /// The 10 achievements of NetRumble. Each value is the ID of the achievement on the title,
    /// as Godot NetRumble's <c>docs/achievements2017.xml</c> publishes it,
    /// and as NetRumble's record of the title's service settings lists it.
    /// </summary>
    /// <remarks>
    /// An ID ties a rule to the name, the description and the gamerscore that the title published,
    /// so no value may change. The names are Godot's names of the rules.
    /// Zero is not an achievement, so an unset value never reads as one.
    /// </remarks>
    public enum AchievementId : byte
    {
        /// <summary>"Shakedown Cruise": finish a match.</summary>
        FirstMatch = 1,

        /// <summary>"Space Debris": get destroyed.</summary>
        FirstDeath = 2,

        /// <summary>"First Blood": destroy an enemy ship.</summary>
        FirstKill = 3,

        /// <summary>"Rumble Champion": win a match with 2 or more players. Bots count.</summary>
        MatchWon = 4,

        /// <summary>"Untouchable": win a match with no death in it.</summary>
        FlawlessWin = 5,

        /// <summary>"Arms Dealer": fire each weapon type.</summary>
        AllWeapons = 6,

        /// <summary>"Fully Buffed": collect each buff type.</summary>
        AllBuffs = 7,

        /// <summary>"Rock Breaker": destroy 250 asteroids.</summary>
        Asteroids = 8,

        /// <summary>"Full House": finish a match in each game mode, with 3 or more human players.</summary>
        AllModes = 9,

        /// <summary>"Centurion": destroy 100 enemy ships.</summary>
        Centurion = 10,
    }
}
