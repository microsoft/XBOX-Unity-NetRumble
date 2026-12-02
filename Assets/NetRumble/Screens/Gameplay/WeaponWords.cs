// The text of each weapon and each buff of a ship, for the weapon line of the HUD.
// Ported from Godot NetRumble gameplay_screen.gd,
// weapon_library.gd and nr_types.gd.
#nullable enable

using NetRumble.Core;
using NetRumble.Text;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>The text of each weapon and each buff of a ship.</summary>
    internal static class WeaponWords
    {
#pragma warning disable CS8524 // A value outside the enumeration has no words. A missing value still shows as CS8509.
        /// <summary>The name of a weapon.</summary>
        public static TextId Of(WeaponType weapon) => weapon switch
        {
            WeaponType.Laser => TextId.WeaponLaser,
            WeaponType.DoubleLaser => TextId.WeaponDoubleLaser,
            WeaponType.TripleLaser => TextId.WeaponTripleLaser,
            WeaponType.Rocket => TextId.WeaponRocket,
            WeaponType.QuadLaser => TextId.WeaponQuadLaser,
            WeaponType.SpreadShot => TextId.WeaponSpreadShot,
            WeaponType.ScatterGun => TextId.WeaponScatterGun,
            WeaponType.BeamLance => TextId.WeaponBeamLance,
            WeaponType.PulseBeam => TextId.WeaponPulseBeam,
            WeaponType.HomingMissile => TextId.WeaponHomingMissile,
            WeaponType.SwarmMissiles => TextId.WeaponSwarmMissiles,
            WeaponType.PlasmaCannon => TextId.WeaponPlasmaCannon,
            WeaponType.Railgun => TextId.WeaponRailgun,
            WeaponType.ShotgunBlast => TextId.WeaponShotgun,
            WeaponType.FlakBurst => TextId.WeaponFlakBurst,
            WeaponType.RicochetGun => TextId.WeaponRicochetGun,
            WeaponType.ChainLightning => TextId.WeaponChainLightning,
            WeaponType.Vulcan => TextId.WeaponVulcan,
            WeaponType.NovaBurst => TextId.WeaponNovaBurst,
            WeaponType.SeekerMines => TextId.WeaponSeekerMines,
        };

        /// <summary>The name of a buff.</summary>
        public static TextId Of(BuffType buff) => buff switch
        {
            BuffType.RapidFire => TextId.BuffRapidFire,
            BuffType.Afterburner => TextId.BuffAfterburner,
            BuffType.Cloak => TextId.BuffCloak,
            BuffType.DoubleDamage => TextId.BuffDoubleDamage,
            BuffType.Overshield => TextId.BuffOvershield,
            BuffType.Regeneration => TextId.BuffRegeneration,
            BuffType.QuickCharge => TextId.BuffQuickCharge,
            BuffType.MultiShot => TextId.BuffMultiShot,
            BuffType.Ricochet => TextId.BuffRicochet,
            BuffType.Vampiric => TextId.BuffVampiric,
        };
#pragma warning restore CS8524
    }
}
