using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

// RetroCamera creates the active HUD reticle by instantiating its inactive prefab.
// OnEnable also covers HUD rebuilds without a per-frame search.
public sealed class ActionReticle : MonoBehaviour
{
    private static ActionReticle? current;
    private static readonly Dictionary<string, Sprite> sprites = new();
    private Image? graphic;
    private Sprite? original;
    public ActionReticle(IntPtr pointer) : base(pointer) { }

    public void OnEnable()
    {
        if (graphic == null)
        {
            graphic = GetComponent<Image>();
            if (graphic == null) return;
            original = graphic.sprite;
        }
        current = this;
        Refresh();
    }
    public void OnDestroy() { if (current == this) current = null; }

    internal static void Refresh()
    {
        if (current == null || current.graphic == null) return;
        var style = RetroCameraBridge.SelectedStyle;
        current.graphic.sprite = RetroCameraBridge.InAction && style > 1
            ? SpriteFor(RetroCameraBridge.Styles[style]) ?? current.original : current.original;
    }

    private static Sprite? SpriteFor(string name)
    {
        if (sprites.TryGetValue(name, out var cached) && cached != null) return cached;
        using var stream = typeof(ActionReticle).Assembly.GetManifestResourceStream("ClassV1.Crosshairs." + name.Replace(" ", "") + ".png");
        if (stream == null) return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        if (!ImageConversion.LoadImage(texture, bytes.ToArray(), true)) { Destroy(texture); return null; }
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
        sprite.name = "Kenney " + name;
        sprite.hideFlags = texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return sprites[name] = sprite;
    }
    internal static void Release()
    {
        if (current != null && current.graphic != null) current.graphic.sprite = current.original;
        current = null;
        foreach (var sprite in sprites.Values)
        {
            if (sprite == null) continue;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
        sprites.Clear();
    }
}