using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using ClassV1.Input;
using UnityEngine;

var scratch = Path.Combine(Path.GetTempPath(), "classv1-bindings-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var file = Path.Combine(scratch, "test.cfg");
try
{
    // Configure BepInEx's paths before constructing ConfigFile outside the game.
    Directory.CreateDirectory(Path.Combine(scratch, "VRising_Data"));
    Paths.SetExecutablePath(Path.Combine(scratch, "VRising.exe"), scratch, scratch, false, Array.Empty<string>());
    ClassBindingSettings Load() => new(new ConfigFile(file, false));
    var settings = Load();
    const string warden = "Grave Warden (Reaper)", raider = "Raider (Axes)";
    Check(ClassBindingProfiles.Titles.Distinct().Count() == 14, "fourteen distinct class profiles");
    foreach (string? title in ClassBindingProfiles.Titles.Prepend<string?>(null))
        Check(ClassSlots.MenuOrder.All(s => settings.Key(s, title) == KeyCode.None), "unbound fresh profile");
    File.WriteAllText(file, "[Input]\nElusiveStrike = G\n\n[Class Slots]\nToggleClass = C\nSecondary = Mouse1\n");
    settings = Load();
    Check(settings.Key(ClassSlot.WeaponSkill3, null) == KeyCode.G && settings.Key(ClassSlot.Secondary, null) == KeyCode.Mouse1 &&
        settings.Key(ClassSlot.ToggleClass, null) == KeyCode.C, "legacy and current saved keys survive");
    if (args.Length == 1)
    {
        File.Copy(args[0], file, true);
        var existing = new ConfigFile(file, false);
        var expected = ClassSlots.MenuOrder.Select(s => existing.Bind("Class Slots", s.ToString(), KeyCode.None).Value).ToArray();
        settings = Load();
        Check(ClassSlots.MenuOrder.Select(s => settings.Key(s, null)).SequenceEqual(expected), "installed base keys survive migration");
        Console.WriteLine("Migrated the saved keys from a disposable profile copy: " + string.Join(", ", expected));
    }
    File.AppendAllText(file, "\n[MigrationFixture]\n");
    var legacyConfig = new ConfigFile(file, false);
    legacyConfig.Bind("Class Binding Profiles", warden, "").Value = "99,324,97,98,100,101";
    legacyConfig.Save();
    settings = Load();
    settings.SetKey(null, ClassSlot.JavelinRecall, KeyCode.J);
    Check(settings.Key(ClassSlot.JavelinRecall, warden) == KeyCode.J && settings.Key(ClassSlot.Secondary, warden) == KeyCode.Mouse1,
        "legacy class inherits Universal recall and retains its six keys");
    settings.SetKey(warden, ClassSlot.JavelinRecall, KeyCode.None);
    Check(Load().Key(ClassSlot.JavelinRecall, warden) == KeyCode.None && settings.Key(ClassSlot.JavelinRecall, raider) == KeyCode.J,
        "explicit class unbind survives reload");
    settings.CopyBase(warden);
    settings.SetKey(null, ClassSlot.ToggleClass, KeyCode.C);
    settings.SetKey(null, ClassSlot.Secondary, KeyCode.Mouse1);
    settings.SetKey(null, ClassSlot.WeaponSkill3, KeyCode.G);
    settings.SetKey(warden, ClassSlot.WeaponSkill3, KeyCode.C);
    Check(settings.Key(ClassSlot.ToggleClass, warden) == KeyCode.None &&
        settings.Key(ClassSlot.WeaponSkill3, raider) == KeyCode.G && settings.Key(ClassSlot.ToggleClass, null) == KeyCode.C,
        "duplicate clearing and edits are class-local");
    settings.SetKey(null, ClassSlot.Secondary, KeyCode.Z);
    settings = Load();
    Check(settings.Key(ClassSlot.Secondary, warden) == KeyCode.Mouse1 && settings.Key(ClassSlot.Secondary, raider) == KeyCode.Z &&
        settings.Key(ClassSlot.ToggleClass, warden) == KeyCode.None, "independent snapshot and explicit unbind survive reload");
    settings.SetKey(raider, ClassSlot.Secondary, KeyCode.X);
    settings.CopyBase(warden);
    Check(settings.Key(ClassSlot.Secondary, warden) == KeyCode.Z && settings.Key(ClassSlot.Secondary, raider) == KeyCode.X,
        "reset affects the selected class only");
    settings.CopyBase(null);
    settings.SetKey(null, ClassSlot.Secondary, KeyCode.Y);
    settings.SetKey(warden, ClassSlot.Secondary, KeyCode.None);
    settings = Load();
    Check(ClassBindingProfiles.Titles.All(t => settings.Key(ClassSlot.Secondary, t) == (t == warden ? KeyCode.None : KeyCode.Z)) &&
        settings.Key(ClassSlot.Secondary, null) == KeyCode.Y, "copy-all writes fourteen independent snapshots and reloads");
    Console.WriteLine("Passed fresh defaults, migration, class editing, duplicates, reset, copy-all and persistence.");
}
finally
{
    // Keep cleanup restricted to this test's uniquely named scratch directory.
    File.Delete(file);
    var core = Path.Combine(scratch, "config", "BepInEx.cfg");
    if (File.Exists(core)) File.Delete(core);
    var configDir = Path.GetDirectoryName(core)!;
    if (Directory.Exists(configDir)) Directory.Delete(configDir);
    Directory.Delete(Path.Combine(scratch, "VRising_Data"));
    Directory.Delete(scratch);
}

static void Check(bool success, string what)
{
    if (!success) throw new Exception(what);
}
