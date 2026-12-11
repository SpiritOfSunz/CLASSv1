using ProjectM.UI;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ClassV1.Input;

// The game's mapper owns the Harvest row. The Combat row follows the same slots'
// geometry but owns its graphics, including empty slots.
internal sealed class CombatItemRow
{
    private sealed record Slot(RectTransform Tile, Image Art, TextMeshProUGUI Count, TextMeshProUGUI Key, Image Shade, TextMeshProUGUI Timer);
    private readonly Slot?[] slots = new Slot?[CombatHotbar.Count];
    private ActionBarParent? stock;
    private RectTransform? root;
    private CanvasGroup? visibility;
    private int paintedRevision = -1;
    private double retryArtAt = double.PositiveInfinity;
    private float alpha;
    private bool raycasts, interactable, addedGroup;
    private static readonly Vector2 Center = new(.5f, .5f);

    internal void Paint(ActionBarParent? bar, bool combat, World world)
    {
        if (!combat || bar == null || !bar.gameObject.activeInHierarchy)
        {
            if (root != null || stock != null) Clear();
            return;
        }
        if (stock != bar || root == null)
        {
            Clear();
            var entries = bar.Entries;
            if (entries == null || entries.Count < slots.Length) return;
            for (int i = 0; i < slots.Length; i++)
                if (entries[i] == null || entries[i].IconBackground == null) return;
            stock = bar;
            var parent = bar.transform.parent.GetComponent<RectTransform>();
            root = CooldownHud.Child("CLASSv1 Combat item bar", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            root.SetSiblingIndex(bar.transform.GetSiblingIndex() + 1);
            for (int i = 0; i < slots.Length; i++) slots[i] = Create(i);
            visibility = bar.GetComponent<CanvasGroup>();
            addedGroup = visibility == null;
            if (addedGroup) visibility = bar.gameObject.AddComponent<CanvasGroup>();
            alpha = visibility!.alpha;
            raycasts = visibility.blocksRaycasts;
            interactable = visibility.interactable;
            visibility.alpha = 0;
            visibility.blocksRaycasts = visibility.interactable = false;
            ProbeInput.Events.LogInfo("HUD switched to eight separate Combat item slots.");
        }
        var native = bar.Entries;
        if (native == null || native.Count < slots.Length) { Clear(); return; }
        bool repaint = paintedRevision != CombatHotbar.Revision || Time.realtimeSinceStartupAsDouble >= retryArtAt;
        if (repaint) retryArtAt = double.PositiveInfinity;
        for (int i = 0; i < slots.Length; i++)
        {
            var entry = native[i];
            if (entry == null || entry.IconBackground == null) { Clear(); return; }
            var anchor = entry.IconBackground.rectTransform;
            var lo = root.InverseTransformPoint(anchor.TransformPoint(anchor.rect.min));
            var hi = root.InverseTransformPoint(anchor.TransformPoint(anchor.rect.max));
            var slot = slots[i]!;
            slot.Tile.sizeDelta = new(hi.x - lo.x, hi.y - lo.y);
            slot.Tile.localPosition = (hi + lo) * .5f;
            var actual = CombatHotbar.Read(i);
            if (repaint)
            {
                slot.Art.sprite = CombatHotbar.Art(world, actual.ItemType.GuidHash)?.Icon;
                slot.Art.enabled = slot.Art.sprite != null;
                if (actual.Amount > 0 && !slot.Art.enabled) retryArtAt = Time.realtimeSinceStartupAsDouble + 1;
                slot.Count.text = actual.Amount > 0 ? actual.Amount.ToString() : "";
            }
            double remaining = CombatHotbar.Cooldown(actual.ItemType.GuidHash);
            slot.Shade.enabled = slot.Timer.enabled = remaining > 0;
            if (remaining > 0)
                slot.Timer.text = remaining < 1 ? remaining.ToString("0.0") : System.Math.Ceiling(remaining).ToString("0");
            var key = entry.Hotkey?.Text?.text;
            if (string.IsNullOrWhiteSpace(key)) key = (i + 1).ToString();
            if (slot.Key.text != key) slot.Key.text = key;
        }
        paintedRevision = CombatHotbar.Revision;
    }

    private Slot Create(int index)
    {
        var tile = CooldownHud.Child($"Combat item {index + 1}", root!, Center, Center, Vector2.zero, Vector2.zero);
        CooldownHud.Picture(tile, new Color32(94, 106, 120, 255)).raycastTarget = true;
        var inner = CooldownHud.Child("Background", tile, Vector2.zero, Vector2.one, new(2, 2), new(-2, -2));
        CooldownHud.Picture(inner, new Color32(12, 16, 20, 255));
        var face = CooldownHud.Child("Item", inner, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var art = CooldownHud.Picture(face, Color.white);
        art.preserveAspect = true;
        var overlay = CooldownHud.Child("Cooldown", inner, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var shade = CooldownHud.Picture(overlay, new Color32(6, 9, 13, 173));
        var timer = CooldownHud.Label(overlay, "Time remaining", "", 21);
        timer.raycastTarget = shade.raycastTarget = false;
        shade.enabled = timer.enabled = false;
        var count = CooldownHud.Label(inner, "Count", "", 15);
        count.alignment = TextAlignmentOptions.TopRight;
        var binding = CooldownHud.Child("Binding", tile, new(.25f, 0), new(.75f, 0), new(0, -19), Vector2.zero);
        CooldownHud.Picture(binding, new Color32(17, 21, 26, 235));
        var key = CooldownHud.Label(binding, "Key", "", 14);
        CombatItemTooltip.Register(tile, index, false);
        ClassWeaponBadge.On(tile, EventTriggerType.Drop, e => ModeInventory.Drop(index, e));
        ClassWeaponBadge.On(tile, EventTriggerType.PointerClick, e =>
        {
            if (e.TryCast<PointerEventData>()?.button == PointerEventData.InputButton.Right)
                CombatHotbar.ClickCombatSlot(index);
        });
        return new(tile, art, count, key, shade, timer);
    }

    internal void Clear()
    {
        if (visibility != null)
        {
            visibility.alpha = alpha;
            visibility.blocksRaycasts = raycasts;
            visibility.interactable = interactable;
            if (addedGroup) Object.Destroy(visibility);
        }
        if (root != null) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
        paintedRevision = -1;
        root = null; stock = null; visibility = null;
        System.Array.Clear(slots, 0, slots.Length);
    }
}
