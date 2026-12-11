using System;
using System.Globalization;
using System.Linq;

namespace ClassV1;

internal enum ExtraSkill
{
    SwordPrimary = -2097352908, Whirlwind = -2029046970, Shockwave = 1335008684,
    AxesPrimary = 1691491221, Frenzy = -1968364229, XStrike = -898001858,
    MacePrimary = 722599012, CrushingBlow = 1262003451, Smack = 1121958763,
    SpearPrimary = -208121356, ThousandSpears = 377778793, Harpoon = 830123499,
    ReaperPrimary = 784360484, TendonSwing = -345652149, HowlingReaper = 1461754263,
    GreatswordPrimary = -1428882023, GreatCleaver = -1181502209, DeathFromAbove = -2095151729,
    WhipPrimary = 1752758196, AerialWhipTwirl = 1420346034, EntanglingWhip = -313732628,
    SlasherPrimary = 1470213751, ElusiveStrike = -1545438316, Camouflage = 1438305657,
    ClawsPrimary = 1180130515, Lunge = -496335760, SkeweringLeap = -621324159,
    TwinbladePrimary = 298784800, Javelin = 89236731, SweepingStrike = -1238817965,
    CrossbowPrimary = 1070827786, RainOfBolts = -1760359784, Snapshot = 477749225,
    LongbowPrimary = -8479990, Multishot = -1142698587, GuidedArrow = -149514613,
    DaggersPrimary = 1239800293, RainOfDaggers = 149514079, ReleaseDaggers = 1398187000,
    PistolsPrimary = -1490887838, FanTheHammer = 760344149, ExplosiveBullet = 66606146
}

internal static class ExtraSkills
{
    internal const int JavelinDash = 210529811;
    internal const int SpearChannel = -657549570;
    internal const int SpearImpale = 1250277114;
    internal static int RecastGroup(this ExtraSkill skill) => skill switch
    {
        ExtraSkill.Javelin => JavelinDash, ExtraSkill.ThousandSpears => SpearImpale,
        ExtraSkill.Lunge => -1161653858, ExtraSkill.Shockwave => 993583640, ExtraSkill.ExplosiveBullet => 1913579080,
        _ => 0
    };
    internal static int RecastBuff(this ExtraSkill skill) => skill switch
    {
        ExtraSkill.Javelin => -1193660016, ExtraSkill.ThousandSpears => SpearChannel,
        ExtraSkill.Lunge => 2019774924, ExtraSkill.Shockwave => 1662716694, ExtraSkill.ExplosiveBullet => -246775707,
        _ => 0
    };

    internal static string RecastLabel(this ExtraSkill skill) => skill switch
    {
        ExtraSkill.Javelin => "DASH", ExtraSkill.ThousandSpears => "IMPALE", _ => "RECAST"
    };

    internal static readonly ExtraSkill[] CooldownSkills = ClassRoster.All
        .SelectMany(c => new[] { c.MainWeapon.Q, c.MainWeapon.E }).ToArray();
    internal static readonly System.Collections.Generic.Dictionary<int, ExtraSkill> Recasts = CooldownSkills
        .Where(s => s.RecastGroup() != 0).ToDictionary(s => s.RecastGroup());
    internal static string Name(this ExtraSkill skill) => skill switch
    {
        ExtraSkill.SwordPrimary => "Sword Primary Attack",
        ExtraSkill.Whirlwind => "Whirlwind",
        ExtraSkill.Shockwave => "Shockwave",
        ExtraSkill.AxesPrimary => "Axes Primary Attack",
        ExtraSkill.Frenzy => "Frenzy",
        ExtraSkill.XStrike => "X-Strike",
        ExtraSkill.MacePrimary => "Mace Primary Attack",
        ExtraSkill.CrushingBlow => "Crushing Blow",
        ExtraSkill.Smack => "Smack",
        ExtraSkill.SpearPrimary => "Spear Primary Attack",
        ExtraSkill.ReaperPrimary => "Reaper Primary Attack",
        ExtraSkill.TendonSwing => "Tendon Swing",
        ExtraSkill.HowlingReaper => "Howling Reaper",
        ExtraSkill.GreatswordPrimary => "Greatsword Primary Attack",
        ExtraSkill.GreatCleaver => "Great Cleaver",
        ExtraSkill.DeathFromAbove => "Death from Above",
        ExtraSkill.WhipPrimary => "Whip Primary Attack",
        ExtraSkill.AerialWhipTwirl => "Aerial Whip Twirl",
        ExtraSkill.EntanglingWhip => "Entangling Whip",
        ExtraSkill.ClawsPrimary => "Claws Primary Attack",
        ExtraSkill.Lunge => "Lunge",
        ExtraSkill.SkeweringLeap => "Skewering Leap",
        ExtraSkill.TwinbladePrimary => "Twinblade Primary Attack",
        ExtraSkill.CrossbowPrimary => "Crossbow Primary Attack",
        ExtraSkill.RainOfBolts => "Rain of Bolts",
        ExtraSkill.Snapshot => "Snapshot",
        ExtraSkill.DaggersPrimary => "Daggers Primary Attack",
        ExtraSkill.RainOfDaggers => "Rain of Daggers",
        ExtraSkill.ReleaseDaggers => "Release Daggers",
        ExtraSkill.PistolsPrimary => "Pistols Primary Attack",
        ExtraSkill.FanTheHammer => "Fan the Hammer",
        ExtraSkill.ExplosiveBullet => "Explosive Bullet",
        ExtraSkill.SlasherPrimary => "Slasher Primary Attack", ExtraSkill.LongbowPrimary => "Longbow Primary Attack",
        ExtraSkill.Multishot => "Multishot", ExtraSkill.GuidedArrow => "Guided Arrow",
        ExtraSkill.ThousandSpears => "A Thousand Spears", ExtraSkill.Harpoon => "Harpoon",
        ExtraSkill.ElusiveStrike => "Elusive Strike", ExtraSkill.Camouflage => "Camouflage",
        ExtraSkill.Javelin => "Javelin", ExtraSkill.SweepingStrike => "Sweeping Strike",
        _ => throw new ArgumentOutOfRangeException(nameof(skill))
    };

    internal static string Prefix(this ExtraSkill skill) => skill switch
    {
        ExtraSkill.Whirlwind => "[CLASSv1-WHIRLWIND1] ",
        ExtraSkill.Shockwave => "[CLASSv1-SHOCKWAVE1] ",
        ExtraSkill.Frenzy => "[CLASSv1-FRENZY1] ",
        ExtraSkill.XStrike => "[CLASSv1-XSTRIKE1] ",
        ExtraSkill.CrushingBlow => "[CLASSv1-CRUSHINGBLOW1] ",
        ExtraSkill.Smack => "[CLASSv1-SMACK1] ",
        ExtraSkill.TendonSwing => "[CLASSv1-TENDONSWING1] ",
        ExtraSkill.HowlingReaper => "[CLASSv1-HOWLINGREAPER1] ",
        ExtraSkill.GreatCleaver => "[CLASSv1-GREATCLEAVER1] ",
        ExtraSkill.DeathFromAbove => "[CLASSv1-DEATHFROMABOVE1] ",
        ExtraSkill.AerialWhipTwirl => "[CLASSv1-AERIALWHIPTWIRL1] ",
        ExtraSkill.EntanglingWhip => "[CLASSv1-ENTANGLINGWHIP1] ",
        ExtraSkill.Lunge => "[CLASSv1-LUNGE1] ",
        ExtraSkill.SkeweringLeap => "[CLASSv1-SKEWERINGLEAP1] ",
        ExtraSkill.RainOfBolts => "[CLASSv1-RAINOFBOLTS1] ",
        ExtraSkill.Snapshot => "[CLASSv1-SNAPSHOT1] ",
        ExtraSkill.RainOfDaggers => "[CLASSv1-RAINOFDAGGERS1] ",
        ExtraSkill.ReleaseDaggers => "[CLASSv1-RELEASEDAGGERS1] ",
        ExtraSkill.FanTheHammer => "[CLASSv1-FANTHEHAMMER1] ",
        ExtraSkill.ExplosiveBullet => "[CLASSv1-EXPLOSIVEBULLET1] ",
        ExtraSkill.ElusiveStrike => "[CLASSv1-CD1] ", ExtraSkill.Camouflage => "[CLASSv1-CAMO1] ",
        ExtraSkill.Multishot => "[CLASSv1-MULTI1] ", ExtraSkill.GuidedArrow => "[CLASSv1-GUIDED1] ",
        ExtraSkill.ThousandSpears => "[CLASSv1-SPEARS1] ", ExtraSkill.Harpoon => "[CLASSv1-HARPOON1] ",
        ExtraSkill.Javelin => "[CLASSv1-JAV1] ", ExtraSkill.SweepingStrike => "[CLASSv1-SWEEP1] ",
        _ => throw new ArgumentOutOfRangeException(nameof(skill))
    };
}

// Times are seconds on the game's server clock, including on the receiving client.
internal readonly record struct CooldownSnapshot(double SentAt, double EndsAt, double Duration, bool CanRecast = false)
{
    public string Encode(ExtraSkill skill = ExtraSkill.ElusiveStrike) =>
        FormattableString.Invariant($"{skill.Prefix()}{SentAt:R} {EndsAt:R} {Duration:R}") +
        (skill.RecastGroup() != 0 ? (CanRecast ? " 1" : " 0") : "");

    public double Remaining(double serverNow) => Math.Max(0, EndsAt - Math.Max(SentAt, serverNow));

    public static bool TryRead(string message, out CooldownSnapshot snapshot, out ExtraSkill skill)
    {
        snapshot = default;
        skill = ExtraSkill.ElusiveStrike;
        if (message == null || !message.StartsWith("[CLASSv1-", StringComparison.Ordinal)) return false;
        foreach (var candidate in ExtraSkills.CooldownSkills)
        {
            var prefix = candidate.Prefix();
            if (!message.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var fields = message.Substring(prefix.Length).Split(' ');
            bool recast = candidate.RecastGroup() != 0;
            if (fields.Length != (recast ? 4 : 3) || !Read(fields[0], out var sent) ||
                !Read(fields[1], out var end) || !Read(fields[2], out var duration) ||
                sent < 0 || end < sent || duration <= 0 || (recast && fields[3] is not ("0" or "1"))) return false;
            skill = candidate;
            snapshot = new CooldownSnapshot(sent, end, duration, recast && fields[3] == "1");
            return true;
        }
        return false;
    }

    private static bool Read(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
