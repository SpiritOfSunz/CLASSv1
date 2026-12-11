using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using Stunlock.Core;
using ProjectM.UI;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

// This component lives on the native player name. Pool activation and destruction
// maintain the list; ordinary NPC entries never get an observer.
public sealed class PlayerPlateView : MonoBehaviour
{
    public PlayerPlateView(IntPtr pointer) : base(pointer) { }
    internal CharacterHUDEntry? Entry;
    internal TextMeshProUGUI? Label;
    internal string? AppliedTitle;
    internal PlateId? Id;
    internal int Index = -1;
    public void OnEnable() { if (Entry != null) ClassNameplates.Enable(this); }
    public void OnDisable() => ClassNameplates.Disable(this);
    public void OnDestroy() => ClassNameplates.Disable(this);
}

[HarmonyPatch]
internal static class ClassNameplates
{
    private sealed class Remote
    {
        internal Entity Actor;
        internal int Views;
        internal bool Sent, Known;
        internal string? Title;
        internal double Retry;
    }

    private static readonly List<PlayerPlateView> views = new();
    private static readonly Dictionary<PlateId, Remote> remotes = new();
    private static readonly List<PlateId> removed = new();
    private static readonly List<string> batch = new();
    private static double nextSend;
    private static IntPtr hudSystem;

    [HarmonyPostfix, HarmonyPatch(typeof(CharacterHUDEntry), nameof(CharacterHUDEntry.Awake))]
    private static void Created(CharacterHUDEntry __instance)
    {
        if (__instance.EntryType != CharacterHUDEntryType.Character || __instance.Name?.Text is not { } name) return;
        var view = name.gameObject.GetComponent<PlayerPlateView>() ?? name.gameObject.AddComponent<PlayerPlateView>();
        view.Entry = __instance;
        if (view.isActiveAndEnabled) Enable(view);
    }

    internal static void Enable(PlayerPlateView view)
    {
        if (!views.Contains(view)) views.Add(view);
    }

    internal static void Disable(PlayerPlateView view)
    {
        views.Remove(view);
        Bind(view, null, default);
        view.Index = -1;
        Hide(view);
    }

    private static void Hide(PlayerPlateView view)
    {
        if (view.Label != null && view.Label.gameObject.activeSelf) view.Label.gameObject.SetActive(false);
    }

    private static void Bind(PlayerPlateView view, PlateId? id, Entity actor)
    {
        if (view.Id == id) return;
        if (view.Id is { } old && remotes.TryGetValue(old, out var previous)) previous.Views--;
        view.Id = id;
        Hide(view);
        if (id is { } current)
        {
            if (!remotes.TryGetValue(current, out var remote)) remotes.Add(current, remote = new());
            if (remote.Views++ == 0) { remote.Known = false; remote.Title = null; remote.Retry = 0; }
            remote.Actor = actor;
        }
        nextSend = 0;
    }

    // Native HUD rows can stay enabled while being reassigned or faded. Verify
    // just the enabled player rows after the game commits the current frame.
    [HarmonyPostfix, HarmonyPatch(typeof(SetCharacterHUDSystem), nameof(SetCharacterHUDSystem.OnUpdate))]
    private static void OnHud(SetCharacterHUDSystem __instance)
    {
        var world = CombatHotbar.CurrentWorld;
        if (world == null || world.Pointer != __instance.World.Pointer) return;
        LocalClassNameplate.ObserveHud(__instance);
        // Already-awake pooled rows can survive HUD/world initialization.
        if (hudSystem != __instance.Pointer && __instance._Instances is { } existing)
        {
            hudSystem = __instance.Pointer;
            for (int i = 0; i < existing.Count; i++) if (existing[i] is { } row) Created(row);
        }
        if (views.Count != 0 && __instance._CharacterHUDSystem is { } source && __instance._Instances is { } instances)
            RefreshViews(world, source.Entries, instances);
        else if (views.Count != 0)
            foreach (var view in views) Bind(view, null, default);
        if (remotes.Count > 0 && Time.realtimeSinceStartupAsDouble >= nextSend) Flush(world);
    }

    private static void RefreshViews(World world, Unity.Collections.NativeArray<CharacterHUDEntry.Data> entries,
        Il2CppSystem.Collections.Generic.List<CharacterHUDEntry> instances)
    {
        for (int v = views.Count - 1; v >= 0; v--)
        {
            var view = views[v];
            var entry = view.Entry;
            var name = entry?.Name?.Text;
            if (entry == null || name == null || !name.isActiveAndEnabled || name.canvasRenderer.cull ||
                name.canvasRenderer.GetAlpha() <= 0 || string.IsNullOrWhiteSpace(name.text) ||
                (entry.RootCanvasGroup != null && entry.RootCanvasGroup.alpha <= 0))
            { Bind(view, null, default); continue; }
            int i = view.Index;
            if ((uint)i >= instances.Count || instances[i] != entry) view.Index = i = instances.IndexOf(entry);
            if ((uint)i >= entries.Length) { Bind(view, null, default); continue; }
            var data = entries[i];
            var em = world.EntityManager;
            if (data.PrefabType != CharacterHUDEntryType.Character || data.Name.Length == 0 ||
                !data.Name.Equals(entry.Name!._CurrentNameFixedString64) ||
                !em.HasComponent<PlayerCharacter>(data.Entity))
            { Bind(view, null, default); continue; }
            if (data.IsLocalPlayer || data.Entity == CombatHotbar.Owner)
            { Bind(view, null, default); continue; }
            if (!em.HasComponent<NetworkId>(data.Entity)) { Bind(view, null, default); continue; }
            var net = em.GetComponentData<NetworkId>(data.Entity);
            if (net.Type != NetworkIdType.Normal) { Bind(view, null, default); continue; }
            var id = new PlateId(net.Normal_Index, net.Normal_Generation);
            Bind(view, id, data.Entity);
            if (remotes[id].Title is { } title) Show(view, name, title); else Hide(view);
        }
    }

    private static void Show(PlayerPlateView view, TextMeshProUGUI name, string title)
    {
        if (view.Label == null)
        {
            var rect = CooldownHud.Child("CLASSv1 player class", name.rectTransform, new(0,1), Vector2.one, Vector2.zero, Vector2.zero);
            rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            rect.pivot = new(.5f,0);
            rect.anchoredPosition = new(0,2);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = name.font;
            text.fontSharedMaterial = name.fontSharedMaterial;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            view.Label = text;
            view.AppliedTitle = null;
        }
        var label = view.Label;
        if (view.AppliedTitle != title) { label.text = title; view.AppliedTitle = title; }
        float size = name.fontSize * .9f;
        if (!Mathf.Approximately(label.fontSize, size) || label.rectTransform.rect.height < 1)
        {
            label.fontSize = size;
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size * 1.45f);
        }
        if (label.color != name.color) label.color = name.color;
        float alpha = name.canvasRenderer.GetAlpha();
        if (!Mathf.Approximately(label.canvasRenderer.GetAlpha(), alpha)) label.canvasRenderer.SetAlpha(alpha);
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
    }

    private static void Flush(World world)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        nextSend = double.PositiveInfinity;
        removed.Clear(); batch.Clear();
        foreach (var (id, remote) in remotes)
        {
            if (remote.Views == 0)
            {
                removed.Add(id);
                if (remote.Sent) batch.Add("-" + id);
            }
            else if (!remote.Known)
            {
                if (remote.Retry <= now) { batch.Add(id.ToString()); remote.Sent = true; remote.Retry = now + 2; }
                nextSend = Math.Min(nextSend, remote.Retry);
            }
            if (batch.Count >= PlateId.BatchSize) Send();
        }
        if (batch.Count != 0) Send();
        foreach (var id in removed) remotes.Remove(id);
        void Send()
        {
            ChatHelper.SendChatMessageOfType(world.EntityManager, ".classplates " + string.Join(",", batch), ChatMessageType.Local, default);
            batch.Clear();
        }
    }

    internal static bool Receive(World world, string text)
    {
        if (text.StartsWith(PlateId.CastPrefix, StringComparison.Ordinal))
        {
            if (world.Pointer != CombatHotbar.CurrentWorld?.Pointer) return true;
            var parts = text.Substring(PlateId.CastPrefix.Length).Split(' ');
            if (parts.Length is 3 or 4 && PlateId.TryRead(parts[0], out var id) && int.TryParse(parts[1], out int group) &&
                double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double start))
            {
                double duration = 0;
                if (parts.Length == 4) double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out duration);
                if (!double.IsFinite(duration) || duration < 0) duration = 0;
                var owner = CombatHotbar.Owner;
                var em = world.EntityManager;
                if (em.HasComponent<NetworkId>(owner) && em.GetComponentData<NetworkId>(owner) == NetworkId.CreateNormal(id.Index,id.Generation))
                    SlasherWeaponVisuals.Queue(owner, group, start, duration);
                else if (remotes.TryGetValue(id, out var remote) && remote.Views > 0)
                    SlasherWeaponVisuals.Queue(remote.Actor, group, start, duration);
            }
            return true;
        }
        if (!text.StartsWith(PlateId.Prefix, StringComparison.Ordinal)) return false;
        if (CombatHotbar.CurrentWorld?.Pointer != world.Pointer) return true;
        foreach (string field in text.Substring(PlateId.Prefix.Length).Split(' '))
        {
            var pair = field.Split('=');
            if (pair.Length != 2 || !PlateId.TryRead(pair[0], out var id) || !int.TryParse(pair[1], out int item) ||
                !remotes.TryGetValue(id, out var remote) || remote.Views == 0) continue;
            remote.Title = item == 0 ? null : WeaponClasses.ForItem(world, new PrefabGUID(item))?.Title;
            remote.Known = true;
        }
        return true;
    }

    internal static void Clear()
    {
        foreach (var view in views) { view.Id = null; view.Index = -1; Hide(view); }
        remotes.Clear(); nextSend = 0; hudSystem = IntPtr.Zero;
        LocalClassNameplate.Clear();
    }
}
