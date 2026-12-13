using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ClassSetup
{
    // Consume the client's existing eight-second FrameTiming records. A sample is
    // a focused window in one mode, so a mean here is a mean of windows.
    internal sealed class PlaytestTiming
    {
        private static readonly Regex Sample = new Regex(
            @"^FrameTiming (Harvest|Combat) fps=(\d{1,10}\.\d{1,6}) meanMs=(\d{1,10}\.\d{1,6}) worstMs=(\d{1,10}\.\d{1,6}) " +
            @"modHudMsPerFrame=(\d{1,10}\.\d{1,6}) modVisualMsPerFrame=(\d{1,10}\.\d{1,6}) visualSamples=(\d{1,10}) renderOverrides=(\d{1,10})$");
        private readonly List<double> fps = new List<double>();
        private double worst, hud, visual;

        internal static string Record(string message, PlaytestTiming harvest, PlaytestTiming combat, int index)
        {
            var match = Sample.Match(message);
            if (!match.Success) return null;
            var mode = match.Groups[1].Value == "Harvest" ? harvest : combat;
            var fields = match.Groups.Cast<Group>().Skip(1).Select(g => g.Value).ToArray();
            mode.fps.Add(double.Parse(fields[1], CultureInfo.InvariantCulture));
            mode.worst = Math.Max(mode.worst, double.Parse(fields[3], CultureInfo.InvariantCulture));
            mode.hud += double.Parse(fields[4], CultureInfo.InvariantCulture);
            mode.visual += double.Parse(fields[5], CultureInfo.InvariantCulture);
            return index + "," + string.Join(",", fields);
        }

        internal string Describe(string name)
        {
            if (fps.Count == 0) return name + " - no complete samples";
            return string.Format(CultureInfo.InvariantCulture,
                "{0} - {1} samples | mean {2:F1} FPS | lowest window {3:F1} FPS | longest frame {4:F2} ms\r\n" +
                "  CLASSv1 CPU per frame, window means - HUD {5:F3} ms, weapon visuals {6:F3} ms",
                name, fps.Count, fps.Average(), fps.Min(), worst, hud / fps.Count, visual / fps.Count);
        }
    }

    internal sealed class Diagnostics
    {
        private readonly bool includePlaytest;
        private Diagnostics(bool includePlaytest) { this.includePlaytest = includePlaytest; }

        internal static string GameLogs {
            get {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    @"AppData\LocalLow\Stunlock Studios");
            }
        }

        private readonly StringBuilder files = new StringBuilder();
        private readonly Dictionary<string,string> system = new Dictionary<string,string>();
        private readonly List<string> plugins = new List<string>();
        private readonly PlaytestTiming harvest = new PlaytestTiming(), combat = new PlaytestTiming();
        private readonly StringBuilder csv = new StringBuilder(
            "Sample,Mode,FPS,MeanFrameMs,WorstFrameMs,ModHudMsPerFrame,ModVisualMsPerFrame,VisualSamples,RenderOverrides\r\n");
        private int samples, sources;
        private const int MaxLogBytes = 8 * 1024 * 1024;

        // Reconstruct selected events instead of copying free-form lines, command
        // arguments, paths, server settings or player chat into an archive.
        private static readonly Regex Header = new Regex(@"^\[(\w+)\s*:\s*([^\]]+)\]\s*(.*)$");
        private static readonly Regex Loaded = new Regex(
            @"^Loading \[(CLASSv1 extra weapon key|CLASSv1 weapon probe|RetroCamera|Strafe Follow|VampireCommandFramework|ServerLaunchFix) ([0-9.]+)\]$");
        private static readonly Regex Hardware = new Regex(
            @"^(operatingSystem|processorType|processorCount|systemMemorySize|graphicsDeviceName|graphicsDeviceType|graphicsMemorySize|Driver|Initialize engine version):\s*([a-zA-Z0-9 .(),_+@®™\[\]-]{1,110})$");
        private static readonly Regex Resolution = new Regex(@"^SetResolution (\d+), (\d+), fullScreenMode (\w+)$");
        private static readonly Regex Graphics = new Regex(
            "^\"(GameFPSCapMode|FPSLimitValue|ShadowQuality|TextureQuality|FsrQualityMode|AntiAliasing)\": (\\d+),?$");
        private static readonly Regex ErrorType = new Regex(@"\b([A-Za-z_][A-Za-z0-9_.]{0,100}Exception)\b");
        private static readonly Regex Stack = new Regex(
            @"^(?:at )?((?:ClassV1|RetroCamera|BepInEx|ProjectM|Il2CppInterop|UnityEngine|Stunlock|System)\.[\w.<>+:'|]+)\s*\(");
        private static readonly Regex KnownEvent = new Regex(
            @"^(ClassMode|ModeDeclined|ExtraKeyDeclined|CombatNodePayout|CombatInventory|CombatItemPrepare|CombatItemFinish|" +
            @"Combat inventory (?:deposit|withdraw)|Combat item input|Native item request|Native weapon model attached|" +
            @"CombatCast|PrimaryStarted|CastStarted|Extra key ignored|First private launch|Holding the first local connection|" +
            @"PrimaryRequest|PrimaryCooldownBlocked|Secondary press had no spare input capacity|Server declined Elusive Strike|" +
            @"Private world ready|CLASSv1 Private Game recognized|CLASSv1 host recognized|Local host exited|HarvestBegin|HarvestEnd)\b");
        private static readonly Regex EventField = new Regex(
            @"\b(?:utc=\d{4}-\d\d-\d\dT[\d:.]+Z|(?:held|group|ability|weapon|displayed|withheld|item|slot|count|packIndex|before|combatAfter|packAfter|readyAt|time)=-?\d+(?:[.,]\d+)?|" +
            @"combat=(?:True|False)|requested=(?:combat|harvest)|reason=(?:cooldown [\d.,]+s|current action or state))\b");
        private static readonly Regex Skill = new Regex(
            @"^(?:Sent |Requested |ExtraKeyDeclined .*?skill=)([A-Za-z '-]{1,40}?)(?: on | utc=| actor=)");
        private static readonly Regex Secondary = new Regex(@"^Native ([A-Za-z ]{1,25}) primary \S+ (Down|Up) utc=");
        private static readonly Regex HudSync = new Regex(@"^[A-Za-z]{1,42} HUD synchronized with the server\.$");
        private static readonly Regex Failure = new Regex(
            @"\b(failed to load|missing dependency|timed out|connection failed|no response from remote host|out of memory|access violation|fatal error|crash|device lost|disconnected|cooldown|out of range|" +
            @"Action Camera integration unavailable|because of process filters|Initializing NewsPanel|NewsEntries|SetConsoleReady|CharacterInfoPanel|Attempting to localize keys|signatures have been exhausted)\b",
            RegexOptions.IgnoreCase);

        internal static string Export(string directory, Role role, string logs, string target, bool includePlaytest)
        {
            string root = InstallEngine.Validate(directory, role);
            if (!Packages.IgnoreCase.Equals(Path.GetExtension(target), ".zip"))
                throw new IOException("Choose a file ending in .zip.");
            var report = new Diagnostics(includePlaytest);
            using (var data = new MemoryStream()) {
                using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true)) {
                    if (role != Role.Server) {
                        report.ReadModLogs(zip, root, "BepInEx", "client");
                        report.Read(zip, logs, "VRising/Player.log", "client/Player.log");
                    }
                    if (role == Role.Host) {
                        report.ReadModLogs(zip, root, "BepInEx_Server", "private-server");
                        report.Read(zip, logs, "VRising/Player-server.log", "private-server/Player-server.log");
                    }
                    if (role == Role.Server) {
                        report.ReadModLogs(zip, root, "BepInEx", "dedicated-server");
                        report.Read(zip, logs, "VRisingServer/Player.log", "dedicated-server/Player.log");
                    }
                    if (report.sources == 0)
                        throw new IOException("No readable playtest logs found. Check the selected folder and play a session first.");
                    if (report.samples > 0) Write(zip, "FrameTiming.csv", report.csv.ToString());
                    Write(zip, "Summary.txt", report.Summary(root, role));
                }
                SafeFiles.Write(Path.GetFullPath(target), data.ToArray());
            }
            string detail = !includePlaytest ? "Retail report from existing logs." :
                role == Role.Server ? "Dedicated server report." :
                report.samples == 0 ? "No complete FPS samples found." : report.samples + " FPS samples.";
            return "Saved to " + target + "\r\n" + detail + " Review the ZIP before sharing it.";
        }

        private static void Write(ZipArchive zip, string name, string text)
        {
            using (var writer = new StreamWriter(zip.CreateEntry(name).Open(), Packages.Utf8))
                writer.Write(text);
        }

        private void ReadModLogs(ZipArchive zip, string root, string folder, string label)
        {
            foreach (string file in new[] { "LogOutput.log", "ErrorLog.log" })
                Read(zip, root, folder + "/" + file, label + "/" + file);
        }

        private void Read(ZipArchive zip, string root, string relative, string name)
        {
            string contents;
            DateTime date;
            bool clipped;
            try {
                string path = SafeFiles.Under(root, relative);
                if (!File.Exists(path)) { files.AppendLine(name + " - missing"); return; }
                date = File.GetLastWriteTimeUtc(path);
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                    long length = stream.Length;
                    if (length == 0) { files.AppendLine(name + " - empty"); return; }
                    clipped = length > MaxLogBytes;
                    using (var reader = new BinaryReader(stream)) {
                        if (clipped) {
                            // Keep startup hardware and plugin data as well as the most recent events.
                            const int first = 256 * 1024;
                            contents = Packages.Utf8.GetString(reader.ReadBytes(first)) + "\n";
                            stream.Position = length - (MaxLogBytes - first);
                            contents += Packages.Utf8.GetString(reader.ReadBytes(MaxLogBytes - first));
                        } else contents = Packages.Utf8.GetString(reader.ReadBytes((int)length));
                    }
                }
            } catch (IOException) { files.AppendLine(name + " - unreadable or locked"); return; }
            catch (UnauthorizedAccessException) { files.AppendLine(name + " - access denied"); return; }

            sources++;
            int warnings = 0, errors = 0, stackLines = 0;
            var output = new StringBuilder();
            bool client = name == "client/LogOutput.log";
            bool player = name == "client/Player.log";
            using (var lines = new StringReader(contents.TrimStart('\uFEFF'))) {
                string raw;
                while ((raw = lines.ReadLine()) != null) {
                    if (raw.Length > 4096) continue;
                    string line = raw.Trim();
                    if (player && ReadSystem(line)) continue;
                    var header = Header.Match(line);
                    string level = header.Groups[1].Value;
                    string source = header.Groups[2].Value;
                    string message = header.Success ? header.Groups[3].Value : line;
                    if (level == "Warning") warnings++;
                    if (level == "Error" || level == "Fatal") errors++;
                    string record = Event(source, level, message, client);
                    if (record == null && stackLines > 0) {
                        var frame = Stack.Match(line);
                        if (frame.Success) { record = "  " + frame.Groups[1].Value; stackLines--; }
                    } else stackLines = record != null && record.Contains("Exception") ? 12 : 0;
                    if (record != null) output.AppendLine(record);
                    if (output.Length > 512 * 1024) {
                        output.Remove(0, output.Length - 384 * 1024);
                        output.Remove(0, output.ToString(0, Math.Min(output.Length, 4096)).IndexOf('\n') + 1);
                        clipped = true;
                    }
                }
            }
            files.AppendFormat(CultureInfo.InvariantCulture, "{0} - {1:u} | {2} warning, {3} error/fatal headers{4}\r\n",
                name, date, warnings, errors, clipped ? " | excerpt" : "");
            if (output.Length > 0) Write(zip, name, output.ToString());
        }

        private bool ReadSystem(string line)
        {
            var match = Hardware.Match(line);
            if (!match.Success) match = Graphics.Match(line);
            if (match.Success) {
                system[match.Groups[1].Value] = match.Groups[2].Value;
                return true;
            }
            var res = Resolution.Match(line);
            if (!res.Success) return false;
            system["Resolution"] = res.Groups[1].Value + " x " + res.Groups[2].Value + " " + res.Groups[3].Value;
            return true;
        }

        private string Event(string source, string level, string message, bool client)
        {
            if (source == "BepInEx") {
                var plugin = Loaded.Match(message);
                if (plugin.Success) {
                    string version = plugin.Groups[1].Value + " " + plugin.Groups[2].Value;
                    if (!plugins.Contains(version)) plugins.Add(version);
                    return "Loaded " + version;
                }
            }
            bool mod = source == "CLASSv1 extra weapon key" || source == "CLASSv1 weapon probe";
            // A previous Dev session can leave log files behind after switching to Retail.
            if (includePlaytest && client && mod && message.StartsWith("FrameTiming ", StringComparison.Ordinal)) {
                string row = PlaytestTiming.Record(message, harvest, combat, samples + 1);
                if (row == null) return null;
                csv.AppendLine(row);
                samples++;
                return "Sample " + samples + " - " + message;
            }
            if (includePlaytest && mod && level == "Info") {
                if (HudSync.IsMatch(message)) return message;
                if (message.StartsWith("Extra key ") && message.Contains(" ignored by "))
                    return "Extra key ignored by UI " + EventField.Match(message).Value;
                var input = Secondary.Match(message);
                if (input.Success)
                    return "Secondary " + input.Groups[1].Value + " " + input.Groups[2].Value + " " + EventField.Match(message).Value;
                var action = KnownEvent.Match(message);
                var skill = Skill.Match(message);
                if (action.Success || skill.Success) {
                    string label = action.Success ? action.Value : message.Split(' ')[0];
                    if (skill.Success) label += " " + skill.Groups[1].Value;
                    return (label + " " + string.Join(" ", EventField.Matches(message).Cast<Match>().Select(m => m.Value))).TrimEnd();
                }
            }
            bool problem = level == "Warning" || level == "Error" || level == "Fatal";
            if (!problem && !message.Contains("Exception") && !message.StartsWith("Crash!!!") &&
                !message.StartsWith("Fatal error") && !message.StartsWith("Out of memory")) return null;
            string prefix = mod || source == "BepInEx" || source == "RetroCamera" || source == "Il2CppInterop" ? source : "Runtime";
            var error = ErrorType.Match(message);
            var cause = Failure.Match(message);
            if (!problem && !error.Success && !cause.Success) return null;
            string issue = error.Success ? error.Value : cause.Value;
            return (prefix + " " + level + " " + issue).Trim();
        }

        private string Summary(string root, Role role)
        {
            var text = new StringBuilder();
            text.AppendLine(includePlaytest ? "CLASSv1 Dev report" : "CLASSv1 Retail report");
            if (!includePlaytest) text.AppendLine("Existing game and loader logs only. Retail does not record CLASSv1 gameplay events or FPS.");
            text.AppendLine("Created " + DateTime.UtcNow.ToString("u"));
            text.AppendLine("Setup " + typeof(Diagnostics).Assembly.GetName().Version.ToString(3) + " | " +
                new[] {"Host & Play", "Join Only", "Dedicated Server"}[(int)role]);
            try {
                using (var reader = new StreamReader(SafeFiles.Under(root, "VERSION"))) {
                    var version = Regex.Match(reader.ReadLine() ?? "", @"^VRising(?:Server)?: (v[\d.]+[-\w.]*)");
                    if (version.Success) text.AppendLine("Installed V Rising " + version.Groups[1].Value);
                }
            } catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            text.AppendLine("Seen loading in logs - " + (plugins.Count == 0 ? "none identified" : string.Join(", ", plugins)));
            if (role != Role.Server && includePlaytest) {
                text.AppendLine("\r\nPERFORMANCE");
                text.AppendLine(harvest.Describe("Harvest"));
                text.AppendLine(combat.Describe("Combat"));
                text.AppendLine("Each sample covers roughly eight seconds of focused play in one mode.");
                text.AppendLine("Frame intervals include the entire game. The two CPU timers measure only the indicated mod work.");
            }
            if (role != Role.Server) {
                text.AppendLine("\r\nCLIENT SYSTEM AND SETTINGS");
                if (system.Count == 0) text.AppendLine("No client hardware details available.");
                foreach (var pair in system) {
                    string unit = pair.Key == "systemMemorySize" || pair.Key == "graphicsMemorySize" ? " MB" : "";
                    text.AppendLine(pair.Key + " = " + pair.Value + unit);
                }
                text.AppendLine("Graphics settings are the game's logged values. FPSLimitValue alone does not show whether the cap is active.");
            }
            text.AppendLine("\r\nLOG SOURCES (last write in UTC)");
            text.Append(files);
            text.AppendLine("Each source is the latest available log and may cover a different launch.");
            text.AppendLine("Only recognized events and error signatures are included. Files with no matching lines are omitted.");
            return text.ToString();
        }
    }
}
