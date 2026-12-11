using ProjectM;
using Stunlock.Core;
using Unity.Entities;

namespace ClassV1.Probe;

internal static class WeaponTierAudit
{
    // Read the installed item prefabs, including early progression items that
    // may only be available through the console. Nothing is equipped or granted.
    internal static void Read(EntityManager em, PrefabCollectionSystem prefabs)
    {
        foreach (var weapon in new[] { "Sword", "Reaper", "GreatSword", "Longbow", "Spear" })
        foreach (var tier in new[] { "T01_Bone", "T02_Bone_Reinforced", "T03_Copper", "T04_Copper_Reinforced",
            "T05_Iron", "T06_Iron_Reinforced", "T07_DarkSilver", "T08_Sanguine", "T09_ShadowMatter", "Unique_T08_Variation01" })
        {
            string name = $"Item_Weapon_{weapon}_{tier}";
            if (!prefabs.SpawnableNameToPrefabGuidDictionary.TryGetValue(name, out var id) ||
                !prefabs._PrefabLookupMap.TryGetValue(id, out var item) || !em.HasComponent<EquippableData>(item)) continue;
            var equip = em.GetComponentData<EquippableData>(item);
            int primary = 0, q = 0, e = 0;
            if (prefabs._PrefabLookupMap.TryGetValue(equip.BuffGuid, out var buff) && em.HasBuffer<ReplaceAbilityOnSlotBuff>(buff))
            {
                foreach (var row in em.GetBuffer<ReplaceAbilityOnSlotBuff>(buff, true))
                {
                    if (row.Slot == 0) primary = row.NewGroupId.GuidHash;
                    if (row.Slot == 1) q = row.NewGroupId.GuidHash;
                    if (row.Slot == 4) e = row.NewGroupId.GuidHash;
                }
            }
            ClassProbe.Events.LogInfo($"TierAudit item={name} family={equip.WeaponType} equipBuff={equip.BuffGuid.GuidHash} primary={primary} q={q} e={e} class={WeaponClasses.ForItem(em.World, id)?.Title ?? "unregistered"}");
        }
    }
}
