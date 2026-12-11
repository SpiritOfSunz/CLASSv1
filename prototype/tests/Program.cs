using System;
using System.Linq;
using System.Collections.Generic;
using ClassV1;
using ClassV1.Input;

BindingMenuChecks.Run();
var pairs = new HashSet<string>();
Check(ClassRoster.All.Length == 14 && ClassRoster.All.Select(c => c.MainWeapon).Distinct().Count() == 14, "fourteen unique main weapons");
foreach (var kit in ClassRoster.All)
{
    var weapons = new[] { kit.MainWeapon, kit.SecondaryWeapon, kit.ThirdWeapon };
    Check(weapons.Distinct().Count() == 3, kit.Title + " distinct weapons");
    for (int i = 0; i < weapons.Length; i++)
        for (int j = i + 1; j < weapons.Length; j++)
            Check(pairs.Add(string.Join("/", new[] { weapons[i].Name, weapons[j].Name }.OrderBy(n => n))), kit.Title + " unique pair");
    var skills = new[] { kit.SecondaryWeapon.Primary, kit.SecondaryWeapon.Q, kit.SecondaryWeapon.E, kit.ThirdWeapon.Q, kit.ThirdWeapon.E };
    Check(ClassSlots.Ordered.Select(s => kit.Kit[s]).SequenceEqual(skills), kit.Title + " binding and HUD order");
    Check(skills.Skip(1).All(s => kit.Kit.CooldownSlot(s).HasValue && ExtraSkills.CooldownSkills.Contains(s)), kit.Title + " four separate skills");
    Check(kit.Kit.CooldownSlot(kit.MainWeapon.Q) == null && kit.Kit.CooldownSlot(kit.MainWeapon.E) == null, kit.Title + " native main Q/E");
}
Check(ExtraSkills.Recasts.Count == 5 && ExtraSkills.Recasts.All(r => r.Value.RecastBuff() != 0 && r.Value.RecastGroup() == r.Key), "five native recast windows");
Console.WriteLine("Passed all 14 CLASSv1 loadouts, 42 unique weapon pairs, and 56 additional skill assignments.");
foreach (var skill in new[] { ExtraSkill.SlasherPrimary, ExtraSkill.ElusiveStrike, ExtraSkill.Camouflage })
    Check(SlasherAppearance.UsesBlades((int)skill), "Slasher action requests the paired weapon");
Check(SlasherAppearance.UsesBlades(-13231823), "Camouflage empowered Secondary uses both blades");
foreach (int group in new[] { 0, 784360484, -345652149, 1461754263, ExtraSkills.JavelinDash, (int)ExtraSkill.Javelin, (int)ExtraSkill.SweepingStrike })
    Check(!SlasherAppearance.UsesBlades(group), "unrelated actions use their ordinary appearance");
Check(SlasherAppearance.Counterpart("Item_Weapon_Reaper_T05_Iron") == "Item_Weapon_Slashers_T05_Iron" &&
    SlasherAppearance.Counterpart("Item_Weapon_Reaper_T06_Iron_UndeadGeneral") == "Item_Weapon_Slashers_T06_Iron_Reinforced" &&
    SlasherAppearance.Counterpart("Item_Weapon_Reaper_Unique_T08_Variation01") == "Item_Weapon_Slashers_Unique_T08_Variation01" &&
    SlasherAppearance.Counterpart("Item_Weapon_Spear_T05_Iron") == null, "tier and family matching");
Console.WriteLine("Passed Slasher action, ambush and visual tier selection checks.");
Check(PlateId.TryRead("42.255", out var firstPlate) && firstPlate.ToString() == "42.255" &&
    PlateId.TryRead("42.0", out var reusedPlate) && firstPlate != reusedPlate, "new occupant of a recycled network ID");
foreach (var invalid in new[] { "", "42", "-1.0", "1.-1", "42.256", "42.1.2", "1e8.3", "2147483648.1" })
    Check(!PlateId.TryRead(invalid, out _), "malformed nameplate address " + invalid);
var tooltipGesture = new TooltipGesture();
tooltipGesture.Sample(false, true, 1);
Check(tooltipGesture.Expanded, "short tap between HUD paints pins class details");
tooltipGesture.Sample(true, true, 2);
tooltipGesture.Sample(false, false, 2.1);
Check(!tooltipGesture.Expanded, "second tap collapses class details");
tooltipGesture.Sample(true, true, 3);
Check(tooltipGesture.Expanded, "holding shows class details");
tooltipGesture.Sample(false, false, 3.5);
Check(!tooltipGesture.Expanded, "release after hold closes class details");
tooltipGesture.Sample(false, true, 4);
tooltipGesture.Sample(false, true, 4.01);
Check(tooltipGesture.Expanded, "an input edge visible in two updates toggles only once");
tooltipGesture.Sample(true, false, 5);
tooltipGesture.Sample(false, false, 5.4);
Check(tooltipGesture.Expanded, "a hold while pinned preserves details on release");
tooltipGesture.Toggle();
Check(!tooltipGesture.Expanded, "Equipment Details button can turn off a keyboard pin");
tooltipGesture.Toggle();
Check(tooltipGesture.Expanded, "Equipment Details button works without a keyboard action");
var debuffs = new HudRowLift();
Equal(82, debuffs.Position(10, 72), "Combat lifts the native debuff row by the extra ability height");
Equal(82, debuffs.Position(82, 72), "repeated HUD paints do not accumulate lift");
Equal(62, debuffs.Position(82, 52), "scaled class tiles supply their new height");
Equal(72, debuffs.Position(20, 52), "a native HUD reflow establishes a new baseline");
Equal(20, debuffs.Position(72, 0), "Harvest restores the latest native position");
Console.WriteLine("Passed tooltip tap, hold, pin and repeated-edge checks, and debuff row scaling, reflow and restoration.");
var impacts = new ResourceImpacts<int>();
impacts.Record(1, 10, 100, true, 1);
impacts.Record(1, 20, 101, false, 1);
Check(impacts.WasCombat(1, 10, 100, 1.03) && !impacts.WasCombat(1, 20, 101, 1.03), "only combat finisher loses node payout");
Check(!impacts.WasCombat(2, 10, 100, 1.03) && !impacts.WasCombat(1, 0, 100, 1.03), "other node and environmental kills keep native yield");
impacts.Record(1, 10, 101, false, 2);
Check(!impacts.WasCombat(1, 10, 0, 2.03) && !impacts.WasCombat(1, 10, 101, 2.03), "a harvest finisher supersedes earlier combat damage");
impacts.Record(1, 10, 100, true, 4);
impacts.Prune(7);
Check(impacts.WasCombat(1, 10, 100, 4.03) && impacts.WasCombat(1, 10, 0, 4.03), "pruning an older impact preserves the newer hit");
impacts.Prune(10);
Check(!impacts.Any, "combat hit records expire");
Console.WriteLine("Passed resource last-hit ownership, mixed attackers, mode changes and expiry.");
var initialMode = new ClassModeState();
var combat = initialMode.Switch(10);
var harvest = combat.Switch(13);
var locked = initialMode.Switch(10, -2081286944);
Check(ClassModeState.TryRead(locked.Encode(11), out var same, out _) && same == locked &&
    same.Weapon == -2081286944 && same.Switch(13).Weapon == 0, "locked item survives sync and clears in Harvest");
Check(ClassModeState.TryRead("[CLASSv1-MODE1] 0 11 0", out var oldMode, out _) && oldMode.Weapon == 0 &&
    !ClassModeState.TryRead("[CLASSv1-MODE1] 1 11 13 bad", out _, out _), "old and malformed selection snapshots");
foreach (var mask in new[] { 0, 1, 2, 3 })
{
    var tier = locked with { SkillUnlocks = mask };
    Check(ClassModeState.TryRead(tier.Encode(11), out var synced, out _) && synced == tier,
        "equipped weapon unlocks survive mode sync, mask " + mask);
}
Check(!ClassModeState.TryRead("[CLASSv1-MODE1] 1 11 13 -2081286944 4", out _, out _), "invalid weapon unlock bits");
Check(initialMode.Label(false) == "Harvest Mode" && combat.Label(false) == "Combat Mode", "idle mode labels");
Check(combat.Label(true) == "Harvest Mode Cooldown" && harvest.Label(true) == "Combat Mode Cooldown", "return-direction labels");
Check(!combat.CanSwitch(12.999) && combat.CanSwitch(13) && !harvest.CanSwitch(15.99) && harvest.CanSwitch(16), "three seconds both ways");
Check(ClassModeState.TryRead(combat.Encode(11), out var parsedMode, out var modeTime) && parsedMode == combat && modeTime == 11, "mode snapshot");
Check(!ClassModeState.TryRead("[CLASSv1-MODE1] 0 11 18", out _, out _), "invalid cooldown duration");
Console.WriteLine("Passed mode snapshot, binding position, both cooldown directions and the three-second boundary.");
var roles = ClassSlots.Ordered;
var labels = new[] { "Secondary", "Weapon Skill 3", "Weapon Skill 4", "Weapon Skill 5", "Weapon Skill 6" };
var wardenSkills = new[] { ExtraSkill.SlasherPrimary, ExtraSkill.ElusiveStrike, ExtraSkill.Camouflage, ExtraSkill.Javelin, ExtraSkill.SweepingStrike };
var swappedSubs = new ClassLoadout(ExtraSkill.SlasherPrimary, ExtraSkill.Javelin, ExtraSkill.SweepingStrike, ExtraSkill.ElusiveStrike, ExtraSkill.Camouflage);
Check(roles.Length == labels.Length, "five global class bindings");
for (int i = 0; i < roles.Length; i++)
{
    var slot = roles[i];
    var skill = wardenSkills[i];
    Check(slot.Label() == labels[i] && ClassLoadout.GraveWarden[slot] == skill, $"binding and HUD order at {slot}");
    Check(ClassLoadout.GraveWarden.CooldownSlot(skill) == (slot == ClassSlot.Secondary ? null : slot), $"cooldown routing for {skill}");
}
Check(swappedSubs[ClassSlot.WeaponSkill3] == ExtraSkill.Javelin && swappedSubs.CooldownSlot(ExtraSkill.ElusiveStrike) == ClassSlot.WeaponSkill5,
    "bindings keep their slot when a different loadout puts another ability there");
Console.WriteLine("Passed five shared binding labels, HUD order and cooldown routing across loadouts.");

var timer = new HudCountdown();
Check(!timer.Synchronized, "waiting for the initial server snapshot");
Check(timer.Accept(new CooldownSnapshot(500, 510, 10), 20), "initial confirmed cast");
Check(timer.Synchronized && timer.Duration == 10, "server duration");
// Only the frame clock advances here. No attack, input, or further server samples.
for (int frame = 0; frame <= 630; frame++)
{
    double elapsed = frame / 60.0;
    Equal(Math.Max(0, 10 - elapsed), timer.Remaining(20 + elapsed), $"idle frame {frame}");
}
timer.Accept(new CooldownSnapshot(504, 510, 10), 31);
Equal(0, timer.Remaining(31), "late retry after reaching ready");
Check(!timer.Accept(new CooldownSnapshot(501, 508, 10), 32), "out-of-order packet ignored");
timer.Accept(new CooldownSnapshot(515, 525, 10), 35);
Equal(10, timer.Remaining(35), "next confirmed cast");
timer.Accept(new CooldownSnapshot(517, 525, 10), 38);
Equal(7, timer.Remaining(38), "retry during cooldown");
timer.Accept(new CooldownSnapshot(519, 521, 10), 39);
Equal(2, timer.Remaining(39), "server correction");
timer.Accept(new CooldownSnapshot(520, 520, 10), 40);
Equal(0, timer.Remaining(40), "authoritative ready state");
var reequipped = new HudCountdown();
reequipped.Accept(new CooldownSnapshot(603.75, 610, 10), 100);
Equal(6.25, reequipped.Remaining(100), "re-equipped mid-cooldown");
Equal(0, reequipped.Remaining(106.25), "ready while idle after re-equip");
Console.WriteLine("Passed 631 idle frames plus retry, stale snapshot, second cast, correction and re-equip checks.");

var strikeHud = new HudCountdown();
var camoHud = new HudCountdown();
var castMessage = new CooldownSnapshot(100, 110, 10).Encode(ExtraSkill.Camouflage);
Check(CooldownSnapshot.TryRead(castMessage, out var camoCast, out var camoSkill) && camoSkill == ExtraSkill.Camouflage, "Camouflage message routes to its own tile");
camoHud.Accept(camoCast, 10);
Check(CooldownSnapshot.TryRead("[CLASSv1-CD1] 101 101 10", out var strikeReady, out var strikeSkill) && strikeSkill == ExtraSkill.ElusiveStrike, "existing Strike snapshot still routes to Strike");
strikeHud.Accept(strikeReady, 11);
Equal(0, strikeHud.Remaining(12), "Strike ready during Camouflage cooldown");
Equal(8, camoHud.Remaining(12), "Camouflage unchanged by Strike synchronization");
Check(!CooldownSnapshot.TryRead("[CLASSv1-CAMO1] 100 99 10", out _, out _), "invalid Camouflage snapshot rejected");
Console.WriteLine("Passed independent Camouflage and Elusive Strike HUD messages and countdowns.");

foreach (var skill in ExtraSkills.CooldownSkills)
{
    var sample = new CooldownSnapshot(10, 18, 8, skill.RecastGroup() != 0);
    Check(CooldownSnapshot.TryRead(sample.Encode(skill), out var decoded, out var routed) &&
        routed == skill && decoded == sample, $"round-trip for {skill.Name()}");
}
Check(ClassLoadout.Beastslayer.Secondary == ExtraSkill.LongbowPrimary &&
    ClassLoadout.Beastslayer[ClassSlot.WeaponSkill3] == ExtraSkill.Multishot &&
    ClassLoadout.Beastslayer[ClassSlot.WeaponSkill4] == ExtraSkill.GuidedArrow &&
    ClassLoadout.Beastslayer[ClassSlot.WeaponSkill5] == ExtraSkill.ThousandSpears &&
    ClassLoadout.Beastslayer[ClassSlot.WeaponSkill6] == ExtraSkill.Harpoon &&
    ClassLoadout.GraveWarden.CooldownSlot(ExtraSkill.Multishot) == null &&
    ClassLoadout.Beastslayer.CooldownSlot(ExtraSkill.Javelin) == null,
    "Beastslayer slots and class isolation");
Check(ExtraSkill.ThousandSpears.RecastGroup() == ExtraSkills.SpearImpale &&
    ExtraSkill.Javelin.RecastGroup() == ExtraSkills.JavelinDash &&
    ExtraSkill.GuidedArrow.RecastGroup() == 0, "Spear and Javelin use separate native recasts");
var javelin = new HudCountdown();
Check(Array.IndexOf(ExtraSkills.CooldownSkills, ExtraSkill.SlasherPrimary) < 0,
    "rebinding a held primary cannot send an extra cooldown cast request");
var sweep = new HudCountdown();
javelin.Accept(new CooldownSnapshot(10, 18, 8), 20);
javelin.Accept(new CooldownSnapshot(11, 18, 8, true), 21);
Check(javelin.CanRecast, "the throw exposes the same-key dash");
sweep.Accept(new CooldownSnapshot(12, 22, 10), 22);
javelin.Accept(new CooldownSnapshot(12, 18, 8), 22);
Check(!javelin.CanRecast && !javelin.Accept(new CooldownSnapshot(11, 18, 8, true), 23),
    "a stale dash window cannot reopen after use or auto-recall");
Equal(5, javelin.Remaining(23), "recast keeps the original throw deadline");
Equal(9, sweep.Remaining(23), "Sweeping Strike keeps its own deadline");
Check(!CooldownSnapshot.TryRead("[CLASSv1-JAV1] 10 18 8 2", out _, out _), "invalid recast flag rejected");
Console.WriteLine("Passed four-way skill routing, dash availability, and independent Twinblade countdown checks.");

var primary = new PrimaryHold();
Check(primary.Sample(false, true, true) == PrimaryButton.Idle, "holding on entry stays idle");
Check(primary.Sample(true, true, true) == PrimaryButton.Down, "fresh RMB press");
for (int frame = 0; frame < 500; frame++)
    Check(primary.Sample(false, true, true) == PrimaryButton.Held, "continuous native hold");
Check(primary.Sample(false, false, true) == PrimaryButton.Up, "release edge");
Check(primary.Sample(false, false, true) == PrimaryButton.Idle, "no duplicate release");
Check(primary.Sample(true, true, true) == PrimaryButton.Down, "second press");
Check(primary.Sample(false, true, false) == PrimaryButton.Up, "menu cancels hold");
Check(primary.Sample(false, true, true) == PrimaryButton.Idle, "menu exit requires a fresh press");
Check(primary.Sample(true, true, false) == PrimaryButton.Idle, "blocked click ignored");
primary.Sample(true, true, true);
primary.Reset();
Check(primary.Sample(false, true, true) == PrimaryButton.Idle, "weapon or world change cancels ownership");
Console.WriteLine("Passed native press, 500 held samples, release, menu and world-change checks.");
NativeSlotChecks.Run();
ChatFocusChecks.Run();

static void Equal(double expected, double actual, string name) =>
    Check(Math.Abs(actual - expected) < 0.000001, $"{name}: expected {expected}, got {actual}");

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
}
