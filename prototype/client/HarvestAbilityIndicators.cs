using System;
using ProjectM.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

// Attach only to the artwork so the stock binding, timer and tooltip stay usable.
internal sealed class HarvestAbilityIndicators
{
    private AbilityBarParent? bar;
    private Marker?[] marks = Array.Empty<Marker?>();
    private Material? barGrayscale;
    private double nextCheck;

    internal void Update(AbilityBarParent? current, double now)
    {
        if (current == null || current != bar)
        {
            Clear();
            if (current == null) return;
            bar = current;
        }
        if (now < nextCheck) return;
        nextCheck = now + 0.25;

        var entries = current.Entries;
        var actions = AbilityBarParent.INPUTS;
        int count = entries?.Count ?? 0;
        if (count != marks.Length)
        {
            for (int i = count; i < marks.Length; i++) marks[i]?.Remove();
            Array.Resize(ref marks, count);
        }
        for (int i = 0; i < count; i++)
        {
            var entry = entries![i];
            Image? target = null;
            if (entry != null && HarvestInputFilter.BlocksBarEntry(entry.name,
                actions != null && i < actions.Length ? actions[i] : null))
            {
                var icon = entry.AbilityIconImage;
                if (icon == null || !icon.gameObject.activeSelf) icon = entry.EmptyAblityIconImage;
                target = icon;
            }
            var mark = marks[i];
            if (mark != null && (target == null || !mark.AttachedTo(target)))
            {
                mark.Remove();
                marks[i] = mark = null;
            }
            if (target == null) continue;
            if (mark == null) marks[i] = mark = new Marker(target.rectTransform);
            var grayscale = entry!.GreyScaleMaterial;
            if (grayscale != null) barGrayscale = grayscale;
            mark.Refresh(target, grayscale != null ? grayscale : barGrayscale);
        }
    }

    private sealed class Marker
    {
        private readonly RectTransform root;
        private readonly Image background, art;
        private static readonly Color Backing = new Color32(16, 16, 16, 255);
        private static readonly Color Dim = new Color32(10, 12, 16, 150);

        internal Marker(RectTransform icon)
        {
            root = CooldownHud.Child("CLASSv1 harvest restriction", icon, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            background = CooldownHud.Picture(root, Dim);
            var face = CooldownHud.Child("Grayscale artwork", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            art = CooldownHud.Picture(face, new Color32(206, 206, 206, 255));
            var slash = CooldownHud.Child("Slash", root, new(.02f, .5f), new(.98f, .5f), new(0, -2), new(0, 2));
            slash.localRotation = Quaternion.Euler(0, 0, 45);
            CooldownHud.Picture(slash, new Color32(255, 102, 105, 255));
        }

        internal bool AttachedTo(Image icon) => root != null && root.parent == icon.rectTransform;

        internal void Refresh(Image icon, Material? grayscale)
        {
            // Read the current sprite each time: weapon swaps and recasts reuse the native slot.
            var sprite = icon.overrideSprite ?? icon.sprite;
            bool showArt = sprite != null && grayscale != null;
            background.color = showArt ? Backing : Dim;
            art.enabled = showArt;
            if (!showArt) return;
            art.sprite = sprite;
            art.material = grayscale;
            art.preserveAspect = icon.preserveAspect;
        }

        internal void Remove()
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }

    internal void Clear()
    {
        foreach (var mark in marks) mark?.Remove();
        marks = Array.Empty<Marker?>();
        barGrayscale = null;
        bar = null;
        nextCheck = 0;
    }
}
