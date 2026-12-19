using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuperPC.Core;

namespace SuperPC.Models
{
    /// <summary>An app whose cache can't be cleaned now because the app is open.</summary>
    public sealed class OpenApp { public string Label; public long Size; public string[] Processes = new string[0]; }

    /// <summary>Finds the caches of the apps on this PC. Many desktop apps are built on Chromium and keep the same folders, so they can be
    /// found by shape. Only the folders named below are ever offered. Passwords, cookies, history, sign-ins and settings sit next to them
    /// in other files and folders, and are never part of the list.</summary>
    public static class AppCaches
    {
        public const string Pages = "Pages and images", Code = "App code", Gpu = "Graphics";
        public static readonly (string dir, string what)[] Safe =
        {
            ("Cache", Pages), ("Code Cache", Code), (@"Service Worker\ScriptCache", Code), ("GPUCache", Gpu), ("DawnGraphiteCache", Gpu), ("DawnWebGPUCache", Gpu), ("DawnCache", Gpu),
        };

        // Handled elsewhere, or not ours to look into.
        static readonly string[] Skip = { "Temp", "Packages", "Programs", "Application Data", "Local Settings", "CrashDumps", "Super PC", "D3DSCache", "npm-cache", "Package Cache", "ConnectedDevicesPlatform" };
        static readonly string[] Browsers = { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data", @"Vivaldi\User Data", @"Chromium\User Data", @"Opera Software", @"Mozilla", @"Microsoft\Windows" };
        static readonly string[] Vendors = { "Microsoft", "Adobe", "NVIDIA Corporation", "Google", "Packages" };
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["discord"] = "Discord", ["discordptb"] = "Discord", ["discordcanary"] = "Discord", ["Code"] = "VS Code", ["Olk"] = "Outlook", ["logioptionsplus"] = "Logi Options+", ["EpicGamesLauncher"] = "Epic Games Launcher", ["Epic Games"] = "Epic Games Launcher",
            ["Ubisoft Game Launcher"] = "Ubisoft Connect", ["Claude-Data"] = "Claude", ["obs-studio"] = "OBS Studio", ["AcroCef"] = "Adobe Acrobat", ["Acrobat"] = "Adobe Acrobat", ["webview2"] = "Adobe Creative Cloud", ["slack"] = "Slack",
            ["Teams"] = "Teams classic", ["NVIDIA Overlay"] = "NVIDIA App", ["Notion"] = "Notion", ["electron-backend"] = "NVIDIA App", ["cep_cache"] = "Adobe Creative Cloud",
        };
        static readonly Dictionary<string, string[]> Processes = new Dictionary<string, string[]>
        {
            ["Discord"] = new[] { "Discord", "DiscordPTB", "DiscordCanary" }, ["VS Code"] = new[] { "Code" }, ["Slack"] = new[] { "slack" }, ["Teams classic"] = new[] { "Teams" }, ["Notion"] = new[] { "Notion" }, ["Figma"] = new[] { "Figma" },
            ["Steam"] = new[] { "steam", "steamwebhelper" }, ["Epic Games Launcher"] = new[] { "EpicGamesLauncher", "EpicWebHelper" }, ["Outlook"] = new[] { "olk" }, ["Claude"] = new[] { "claude" }, ["Asana"] = new[] { "Asana" },
            ["Ubisoft Connect"] = new[] { "upc", "UbisoftConnect" }, ["NVIDIA App"] = new[] { "NVIDIA App", "NVIDIA Overlay" }, ["Adobe Acrobat"] = new[] { "Acrobat", "AcroCEF" }, ["OBS Studio"] = new[] { "obs64" }, ["Copilot"] = new[] { "Copilot", "copilotapphost" },
            ["Adobe Creative Cloud"] = new[] { "Creative Cloud", "Photoshop", "Illustrator", "InDesign", "AfterFX", "Adobe Premiere Pro", "Adobe Media Encoder", "Adobe Audition", "Adobe Bridge", "Lightroom", "CEPHtmlEngine" },
        };
        public static string[] ProcessesOf(string label) => Processes.TryGetValue(label, out var p) ? p : new string[0];

        static List<JunkSource> _found; static DateTime _when;

        public static List<JunkSource> Find()
        {
            lock (Names)
            {
                if (_found != null && DateTime.Now - _when < TimeSpan.FromMinutes(5)) return _found;
                var list = new List<JunkSource>();
                foreach (var root in new[] { Fs.LocalAppData, Fs.AppData })
                    foreach (var e in Dirs(root))
                        if (!Skip.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) Walk(root, e.Path, 0, list);
                Walk(Fs.Temp, Path.Combine(Fs.Temp, "cep_cache"), 0, list);
                _found = list; _when = DateTime.Now;
                return list;
            }
        }

        static IEnumerable<Entry> Dirs(string path) { try { return Fs.Children(path).Where(e => e.IsDir && !e.IsReparse).ToList(); } catch { return new Entry[0]; } }

        static void Walk(string root, string dir, int depth, List<JunkSource> list)
        {
            var rel = dir.Substring(root.Length).Trim('\\');
            if (Browsers.Any(b => rel.Equals(b, StringComparison.OrdinalIgnoreCase)) || !Directory.Exists(dir)) return;
            var kids = Dirs(dir).ToList();
            // A Chromium profile always has at least one of these two next to "Cache". A folder merely called "Cache" isn't enough.
            if (kids.Any(k => k.Name == "Code Cache" || k.Name == "GPUCache"))
            {
                var label = Label(rel);
                foreach (var (sub, what) in Safe) list.Add(new JunkSource { Dir = Path.Combine(dir, sub), Label = label, What = what, Processes = ProcessesOf(label), Profile = dir });
                // Profiles can hold others ("Default" inside a user data folder), so keep looking one level down.
            }
            if (depth >= 5) return;
            foreach (var k in kids) if (!Safe.Any(s => s.dir == k.Name) && k.Name != "node_modules") Walk(root, k.Path, depth + 1, list);
        }

        static string Label(string rel)
        {
            var parts = rel.Split('\\'); var name = parts.Length > 1 && Vendors.Contains(parts[0], StringComparer.OrdinalIgnoreCase) ? parts[1] : parts[0];
            if (Names.TryGetValue(name, out var nice)) return nice;
            if (parts[0].Equals("Adobe", StringComparison.OrdinalIgnoreCase)) return "Adobe Creative Cloud";
            if (name.Count(c => c == '.') >= 2) name = name.Split('.')[1]; // com.company.app
            return name.Length > 1 ? char.ToUpper(name[0]) + name.Substring(1) : name;
        }

        /// <summary>Chromium keeps its cache index open while it runs, so a failed exclusive open means "in use", whatever the app is called.</summary>
        public static bool InUse(string profile)
        {
            foreach (var f in new[] { @"Cache\Cache_Data\index", @"Cache\Cache_Data\data_0", @"GPUCache\index", @"GPUCache\data_0", "lockfile", @"..\lockfile", @"Network\Cookies", "Cookies" })
            {
                var p = Path.Combine(profile, f);
                try { if (File.Exists(p)) using (new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
                catch (IOException) { return true; }
                catch { }
            }
            return false;
        }

        // ---- what the user chose to keep ----
        static string Key(string app, string what) => app + "|" + what;
        public static bool Wanted(JunkSource s) => string.IsNullOrEmpty(s.What) || !Prefs.Shared.CacheKeep.Contains(Key(s.Label, s.What));
        public static void Choose(string app, string what, bool clean)
        {
            var p = Prefs.Shared; p.CacheKeep = p.CacheKeep.Where(k => k != Key(app, what)).Concat(clean ? new string[0] : new[] { Key(app, what) }).ToList(); p.Save();
        }
    }
}
