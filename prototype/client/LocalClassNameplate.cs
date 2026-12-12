using ProjectM;
using ProjectM.Hybrid;
using ProjectM.UI;
using Stunlock.Sequencer;
using TMPro;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

internal static class LocalClassNameplate
{
    private static TextMeshProUGUI? label;
    private static Camera? gameplayCamera;
    private static Entity headOwner, headModel;
    private static Transform? headBone;
    private static double nextBoneLookup;
    private static double nextPaint;
    private static SetCharacterHUDSystem? nativeHud;
    private static Canvas? fallbackCanvas;
    private static CharacterHUDEntry? localRow;
    private static Vector2 projectedHead;
    private static bool rowPositioned;
    private static int rowIndex = -1;
    private static double nextLookup;
#if CLASSV1_DEV
    private static bool reported;
#endif

    internal static void ObserveHud(SetCharacterHUDSystem system)
    {
        if (nativeHud?.Pointer != system.Pointer) { rowIndex = -1; nextLookup = 0; }
        nativeHud = system;
        rowPositioned = false;
        localRow = null;
        var source = system._CharacterHUDSystem;
        var rows = system._Instances;
        if (source == null || rows == null) return;
        var entries = source.Entries;
        var count = System.Math.Min(entries.Length, rows.Count);

        if ((uint)rowIndex >= count || !IsOwner(entries[rowIndex]))
        {
            // The pool may reorder or omit the owner. Only rediscover on a cache miss.
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextLookup) return;
            nextLookup = now + .25;
            rowIndex = -1;
            for (int i = 0; i < count; i++)
                if (IsOwner(entries[i])) { rowIndex = i; break; }
            if (rowIndex < 0) return;
        }
        var data = entries[rowIndex];
        if (data.Position.z <= 0 || !ProjectHead(system.World, data.Entity, out projectedHead)) return;
        localRow = rows[rowIndex];
        var row = localRow;
        var parent = system.EntriesParent?.TryCast<RectTransform>();
        var canvas = system._HudCanvas;
        if (row == null || !row.gameObject.activeInHierarchy || parent == null || canvas == null) return;

        // The native health row can be hundreds of pixels above its projected point at close zoom.
        // Align the bottom of the health frame to that point after native layout has finished.
        var health = row.Health?.FrameImage ?? row.Health?.Image;
        if (health == null || !RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, projectedHead,
            canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var point)) return;
        var frame = health.rectTransform;
        var bounds = frame.rect;
        var bottom = frame.TransformPoint(new Vector3(bounds.center.x, bounds.yMin));
        var root = row.transform;
        root.position += point - bottom;
        rowPositioned = true;
    }

    private static bool IsOwner(CharacterHUDEntry.Data entry) => entry.IsLocalPlayer &&
        entry.Entity == CombatHotbar.Owner && entry.PrefabType == CharacterHUDEntryType.Character;

    internal static void Paint(double now)
    {
        var title = ProbeInput.ActiveProfile;
        var world = CombatHotbar.CurrentWorld;
        if (!CombatHotbar.InCombat || title == null || world == null)
        {
            Hide();
            nextPaint = 0;
            return;
        }
        if (now < nextPaint) return;
        nextPaint = now + 1d / 60;
        var canvas = nativeHud?._HudCanvas;
        var container = nativeHud?.EntriesParent;
        if (canvas == null || container == null || !canvas.isActiveAndEnabled || !container.gameObject.activeInHierarchy)
        {
            var hud = ClassModeHud.GameplayHud;
            if (hud == null || !hud.gameObject.activeInHierarchy) { Hide(); return; }
            if (fallbackCanvas == null) fallbackCanvas = hud.GetComponentInParent<Canvas>();
            canvas = fallbackCanvas;
            container = null;
        }
        if (canvas == null || !canvas.isActiveAndEnabled) { Hide(); return; }
        var parent = container?.TryCast<RectTransform>() ?? canvas.GetComponent<RectTransform>();
        if (parent == null) { Hide(); return; }
        var uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 screen;
        if (container != null && rowPositioned && localRow != null)
        {
            screen = projectedHead;
            if (localRow.RootCanvasGroup != null && localRow.RootCanvasGroup.alpha > .01f)
            {
                RaiseAbove(localRow.Health?.FrameImage ?? localRow.Health?.Image);
                var name = localRow.Name?.Text;
                if (name != null && !string.IsNullOrWhiteSpace(name.text)) RaiseAbove(name);
            }
        }
        else if (!ProjectHead(world, CombatHotbar.Owner, out screen)) { Hide(); return; }
        if (!canvas.pixelRect.Contains(screen) ||
            !RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screen, uiCamera, out var point))
        { Hide(); return; }
        Show(parent, point, title);

        void RaiseAbove(Graphic? graphic)
        {
            if (graphic == null || !graphic.isActiveAndEnabled || graphic.canvasRenderer.cull ||
                graphic.canvasRenderer.GetAlpha() <= .01f) return;
            var rect = graphic.rectTransform;
            var bounds = rect.rect;
            var top = RectTransformUtility.WorldToScreenPoint(uiCamera, rect.TransformPoint(new Vector3(bounds.center.x, bounds.yMax)));
            screen.y = Mathf.Max(screen.y, top.y);
        }
    }

    private static bool ProjectHead(World world, Entity actor, out Vector2 screen)
    {
        screen = default;
        var em = world.EntityManager;
        if (!em.HasComponent<LocalToWorld>(actor) || em.HasComponent<Dead>(actor)) return false;
        if (gameplayCamera == null || !gameplayCamera.isActiveAndEnabled) gameplayCamera = Camera.main;
        if (gameplayCamera == null) return false;

        var point = (Vector3)em.GetComponentData<LocalToWorld>(actor).Position;
        float height = em.HasComponent<CharacterHeightHUD>(actor)
            ? em.GetComponentData<CharacterHeightHUD>(actor).Height._Value : 0;
        if (height <= .1f) height = 2f;
        var model = em.HasComponent<HybridModelUser>(actor) ? em.GetComponentData<HybridModelUser>(actor).HybridEntity : Entity.Null;
        if (model != headModel || actor != headOwner)
        {
            headModel = model;
            headOwner = actor;
            headBone = null;
            nextBoneLookup = 0;
        }
        if (model != Entity.Null && headBone == null && Time.realtimeSinceStartupAsDouble >= nextBoneLookup)
        {
            nextBoneLookup = Time.realtimeSinceStartupAsDouble + .5;
            var models = world.GetExistingSystemManaged<HybridModelSystem>()?.GetEntityToGameObjectMap();
            if (models != null && (models.TryGetValue(model, out var go) || models.TryGetValue(actor, out go)) && go != null)
            {
                var rig = go.GetComponentInChildren<HybridModelBonesComponent>(true);
                if (rig != null && rig.TryGetBone(HybridBoneEnum.Head, out var bone) && bone != null) headBone = bone;
            }
        }
        // The head joint is near the base of the skull. Leave room above the crown,
        // scaled by the form's own HUD height. Use the stock anchor while a model streams.
        point = headBone != null && headBone.gameObject.activeInHierarchy
            ? headBone.position + Vector3.up * (height * .12f)
            : point + Vector3.up * height;
        var projected = gameplayCamera.WorldToScreenPoint(point);
        screen = new(projected.x, projected.y);
        return projected.z > 0;
    }


    private static void Show(RectTransform parent, Vector3 point, string title)
    {
        if (label == null || label.transform.parent != parent)
        {
            ClearLabel();
            var rect = CooldownHud.Child("CLASSv1 own class", parent, new(.5f,.5f), new(.5f,.5f), Vector2.zero, Vector2.zero);
            rect.pivot = new(.5f,0);
            rect.sizeDelta = new(320,30);
            rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (nativeHud?._Instances is { } entries)
            {
                for (int i = 0; i < entries.Count; i++)
                    if (entries[i]?.Name?.Text is { } style)
                    { label.font = style.font; label.fontSharedMaterial = style.fontSharedMaterial; break; }
            }
            label.fontSize = 17;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
        }
        if (label.text != title) label.text = title;
        if ((label.rectTransform.position - point).sqrMagnitude > .000001f) label.rectTransform.position = point;
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
#if CLASSV1_DEV
        if (!reported)
        {
            reported = true;
            ProbeInput.Events?.LogInfo($"Local class nameplate displayed {title}.");
        }
#endif
    }

    private static void Hide()
    {
        if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
    }

    private static void ClearLabel()
    {
        if (label != null) { Hide(); UnityEngine.Object.Destroy(label.gameObject); }
        label = null;
    }

    internal static void Clear()
    {
        ClearLabel();
        nextPaint = 0;
        gameplayCamera = null; headBone = null; headModel = headOwner = Entity.Null; nextBoneLookup = 0; localRow = null; rowPositioned = false; rowIndex = -1; nextLookup = 0;
        nativeHud = null; fallbackCanvas = null;
#if CLASSV1_DEV
        reported = false;
#endif
    }
}
