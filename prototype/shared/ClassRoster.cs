using System.Linq;
using ClassV1.Input;

namespace ClassV1;

internal sealed record WeaponKit(string Name, string ItemStem, int IronItem, ExtraSkill Primary, ExtraSkill Q, ExtraSkill E);

internal sealed record WeaponClass(string Name, WeaponKit MainWeapon, WeaponKit SecondaryWeapon, WeaponKit ThirdWeapon)
{
    internal string Main => MainWeapon.Name;
    internal string Secondary => SecondaryWeapon.Name;
    internal string Third => ThirdWeapon.Name;
    internal int? JavelinSkillNumber => MainWeapon.Q == ExtraSkill.Javelin ? 1 :
        SecondaryWeapon.Q == ExtraSkill.Javelin ? 3 : ThirdWeapon.Q == ExtraSkill.Javelin ? 5 : null;
    internal int MainPrimary => (int)MainWeapon.Primary;
    internal string Title { get; } = $"{Name} ({MainWeapon.Name})";
    internal ClassLoadout Kit { get; } = new(SecondaryWeapon.Primary, SecondaryWeapon.Q, SecondaryWeapon.E, ThirdWeapon.Q, ThirdWeapon.E);
}

// CLASSv1 only. The main weapon keeps its native item abilities, including unique-item variants.
internal static class ClassRoster
{
    internal static readonly WeaponKit Sword = new("Sword", "Sword", -903587404, ExtraSkill.SwordPrimary, ExtraSkill.Whirlwind, ExtraSkill.Shockwave);
    internal static readonly WeaponKit Axes = new("Axes", "Axe", -1579575933, ExtraSkill.AxesPrimary, ExtraSkill.Frenzy, ExtraSkill.XStrike);
    internal static readonly WeaponKit Mace = new("Mace", "Mace", -1714012261, ExtraSkill.MacePrimary, ExtraSkill.CrushingBlow, ExtraSkill.Smack);
    internal static readonly WeaponKit Spear = new("Spear", "Spear", 1853029976, ExtraSkill.SpearPrimary, ExtraSkill.ThousandSpears, ExtraSkill.Harpoon);
    internal static readonly WeaponKit Reaper = new("Reaper", "Reaper", -2081286944, ExtraSkill.ReaperPrimary, ExtraSkill.TendonSwing, ExtraSkill.HowlingReaper);
    internal static readonly WeaponKit Greatsword = new("Greatsword", "GreatSword", -768054337, ExtraSkill.GreatswordPrimary, ExtraSkill.GreatCleaver, ExtraSkill.DeathFromAbove);
    internal static readonly WeaponKit Whip = new("Whip", "Whip", -847062445, ExtraSkill.WhipPrimary, ExtraSkill.AerialWhipTwirl, ExtraSkill.EntanglingWhip);
    internal static readonly WeaponKit Slashers = new("Slashers", "Slashers", -314614708, ExtraSkill.SlasherPrimary, ExtraSkill.ElusiveStrike, ExtraSkill.Camouflage);
    internal static readonly WeaponKit Claws = new("Claws", "Claws", -1333849822, ExtraSkill.ClawsPrimary, ExtraSkill.Lunge, ExtraSkill.SkeweringLeap);
    internal static readonly WeaponKit Twinblade = new("Twinblade", "TwinBlades", -1122389049, ExtraSkill.TwinbladePrimary, ExtraSkill.Javelin, ExtraSkill.SweepingStrike);
    internal static readonly WeaponKit Crossbow = new("Crossbow", "Crossbow", 836066667, ExtraSkill.CrossbowPrimary, ExtraSkill.RainOfBolts, ExtraSkill.Snapshot);
    internal static readonly WeaponKit Longbow = new("Longbow", "Longbow", -1993708658, ExtraSkill.LongbowPrimary, ExtraSkill.Multishot, ExtraSkill.GuidedArrow);
    internal static readonly WeaponKit Daggers = new("Daggers", "Daggers", 1296724931, ExtraSkill.DaggersPrimary, ExtraSkill.RainOfDaggers, ExtraSkill.ReleaseDaggers);
    internal static readonly WeaponKit Pistols = new("Pistols", "Pistols", 769603740, ExtraSkill.PistolsPrimary, ExtraSkill.FanTheHammer, ExtraSkill.ExplosiveBullet);

    internal static readonly WeaponClass[] All = {
        new("Blade Dancer", Sword, Twinblade, Greatsword),
        new("Raider", Axes, Claws, Pistols),
        new("Siegebreaker", Mace, Axes, Greatsword),
        new("Harpooner", Spear, Daggers, Axes),
        new("Grave Warden", Reaper, Slashers, Twinblade),
        new("Beastslayer", Greatsword, Longbow, Spear),
        new("Jailer", Whip, Daggers, Reaper),
        new("Assassin", Slashers, Daggers, Sword),
        new("Bloodhound", Claws, Spear, Sword),
        new("Pit Fighter", Twinblade, Whip, Spear),
        new("Arbalist", Crossbow, Mace, Whip),
        new("Marksman", Longbow, Crossbow, Pistols),
        new("Skirmisher", Daggers, Longbow, Twinblade),
        new("Outlaw", Pistols, Slashers, Whip)
    };
    internal static readonly WeaponClass GraveWarden = All.Single(c => c.MainWeapon == Reaper);
    internal static readonly WeaponClass Beastslayer = All.Single(c => c.MainWeapon == Greatsword);
}
