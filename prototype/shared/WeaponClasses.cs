using ClassV1.Input;
using ProjectM;
using Stunlock.Core;
using Unity.Entities;

namespace ClassV1;

internal static class WeaponClasses
{
    internal static WeaponClass GraveWarden => ClassRoster.GraveWarden;
    internal static WeaponClass Beastslayer => ClassRoster.Beastslayer;

    private static WeaponKit? Weapon(WeaponType family) => family switch
    {
        WeaponType.Sword => ClassRoster.Sword,
        WeaponType.Axes => ClassRoster.Axes,
        WeaponType.Mace => ClassRoster.Mace,
        WeaponType.Spear => ClassRoster.Spear,
        WeaponType.Scythe => ClassRoster.Reaper,
        WeaponType.GreatSword => ClassRoster.Greatsword,
        WeaponType.Whip => ClassRoster.Whip,
        WeaponType.Slashers => ClassRoster.Slashers,
        WeaponType.Claws => ClassRoster.Claws,
        WeaponType.Twinblades => ClassRoster.Twinblade,
        WeaponType.Crossbow => ClassRoster.Crossbow,
        WeaponType.Longbow => ClassRoster.Longbow,
        WeaponType.Daggers => ClassRoster.Daggers,
        WeaponType.Pistols => ClassRoster.Pistols,
        _ => null
    };

    private static readonly System.Collections.Generic.Dictionary<WeaponKit, WeaponClass> classes =
        System.Linq.Enumerable.ToDictionary(ClassRoster.All, c => c.MainWeapon);

    private static readonly System.Collections.Generic.Dictionary<int, WeaponType> visuals = BuildVisuals();
    private static System.Collections.Generic.Dictionary<int, WeaponType> BuildVisuals()
    {
        var result = new System.Collections.Generic.Dictionary<int, WeaponType>();
        foreach (WeaponType family in System.Enum.GetValues(typeof(WeaponType)))
        {
            if (Weapon(family) is not { } weapon) continue;
            foreach (var skill in new[] { weapon.Primary, weapon.Q, weapon.E })
            {
                result.Add((int)skill, family);
                if (skill.RecastGroup() != 0) result.Add(skill.RecastGroup(), family);
            }
        }
        result.Add(-13231823, WeaponType.Slashers);
        // Explosive Bullet starts a separate native firing group after the roll.
        result.Add(-1145923288, WeaponType.Pistols);
        return result;
    }
    internal static WeaponType? VisualFamily(int group) => visuals.TryGetValue(group, out var family) ? family : null;
    internal static WeaponKit? Donor(WeaponClass? kit, WeaponType family)
    {
        var weapon = Weapon(family);
        return kit != null && weapon != null && (kit.SecondaryWeapon == weapon || kit.ThirdWeapon == weapon) ? weapon : null;
    }
    internal static bool UsesVisual(WeaponClass? kit, WeaponType family) => Donor(kit, family) != null;
    internal static WeaponClass? FromFamily(WeaponType family) =>
        Weapon(family) is { } weapon ? classes[weapon] : null;

    internal static bool HasLiveBuff(EntityManager em, Entity who, int id)
    {
        if (id == 0 || !em.Exists(who) || !em.HasBuffer<BuffBuffer>(who)) return false;
        foreach (var buff in em.GetBuffer<BuffBuffer>(who, true))
            if (buff.PrefabGuid.GuidHash == id && em.Exists(buff.Entity) && !em.HasComponent<DestroyTag>(buff.Entity)) return true;
        return false;
    }
    internal static bool SpearRecastAvailable(EntityManager em, Entity who) => HasLiveBuff(em, who, ExtraSkills.SpearChannel);

    internal static bool TryEquipment(World world, PrefabGUID id, out EquippableData data)
    {
        data = default;
        if (id.GuidHash == 0) return false;
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (prefabs == null || !prefabs._PrefabLookupMap.TryGetValue(id, out var prefab) ||
            !world.EntityManager.HasComponent<EquippableData>(prefab)) return false;
        data = world.EntityManager.GetComponentData<EquippableData>(prefab);
        return true;
    }

    private static World? cachedWorld;
    private static readonly System.Collections.Generic.Dictionary<int, WeaponClass?> byItem = new();

    internal readonly record struct WeaponAbilities(int Primary, bool HasFirst, bool HasSecond)
    {
        internal bool Allows(ClassSlot slot) => slot switch
        {
            ClassSlot.Secondary => Primary != 0,
            ClassSlot.WeaponSkill3 or ClassSlot.WeaponSkill5 or ClassSlot.JavelinRecall => HasFirst,
            ClassSlot.WeaponSkill4 or ClassSlot.WeaponSkill6 => HasSecond,
            _ => false
        };
    }

    private static readonly System.Collections.Generic.Dictionary<int, WeaponAbilities> abilitiesByItem = new();

    internal static WeaponAbilities NativeAbilities(World world, PrefabGUID id)
    {
        if (ForItem(world, id) == null) return default;
        if (abilitiesByItem.TryGetValue(id.GuidHash, out var known)) return known;
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        var em = world.EntityManager;
        if (!TryEquipment(world, id, out var equip) || !prefabs._PrefabLookupMap.TryGetValue(equip.BuffGuid, out var buff) ||
            !em.HasBuffer<ReplaceAbilityOnSlotBuff>(buff)) return default;

        int primary = 0;
        bool first = false, second = false;
        foreach (var row in em.GetBuffer<ReplaceAbilityOnSlotBuff>(buff, true))
        {
            if (row.NewGroupId.GuidHash == 0) continue;
            if (row.Slot == 0) primary = row.NewGroupId.GuidHash;
            else if (row.Slot == 1) first = true;
            else if (row.Slot == 4) second = true;
        }
        return abilitiesByItem[id.GuidHash] = new WeaponAbilities(primary, first, second);
    }

    internal static int NativeMainPrimary(World world, PrefabGUID id)
    {
        var primary = NativeAbilities(world, id).Primary;
        return primary != 0 ? primary : ForItem(world, id)?.MainPrimary ?? 0;
    }

    internal static WeaponClass? ForItem(World world, PrefabGUID id)
    {
        if (cachedWorld == null || cachedWorld.Pointer != world.Pointer || !cachedWorld.IsCreated)
        {
            byItem.Clear();
            abilitiesByItem.Clear();
            cachedWorld = world;
        }
        if (id.GuidHash == 0) return null;
        if (byItem.TryGetValue(id.GuidHash, out var known)) return known;
        if (!TryEquipment(world, id, out var data)) return null;
        return byItem[id.GuidHash] = data.EquipmentType == EquipmentType.Weapon ? FromFamily(data.WeaponType) : null;
    }
}
