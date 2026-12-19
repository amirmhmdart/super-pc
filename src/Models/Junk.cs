using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuperPC.Core;

namespace SuperPC.Models
{
    public sealed class FileItem
    {
        public string Path;
        public string Name;
        public long Size;
        public bool Selected = true;
        public string Note = "";
        public DateTime Modified;
        public object Tag;
        public FileItem(string path, long size, bool selected = true, string note = "")
        {
            Path = path; Name = System.IO.Path.GetFileName(path.TrimEnd('\\')); if (string.IsNullOrEmpty(Name)) Name = path;
            Size = size; Selected = selected; Note = note ?? "";
        }
    }

    public enum JunkKind { Temp, Browser, WinCache, Shader, Logs, AppCache, Developer, System, RecycleBin }

    public sealed class JunkSource
    {
        public string Dir;
        public bool Whole;              // the folder itself is junk (vs. its contents)
        public string[] Processes = new string[0]; // skip while any of these run
        public int MinAgeDays;
        public string Label = "";
        public string What = "";         // the kind of cache, shown in "By app"
        public string Profile;           // set when the app was found by shape: checked for use before cleaning
        public string SystemId;          // set for admin-only system junk
    }

    public sealed class JunkGroup
    {
        public JunkKind Kind;
        public List<FileItem> Items = new List<FileItem>();
        public bool Enabled = true;
        public long Size => Items.Where(i => i.Selected).Sum(i => i.Size);
        public long Total => Items.Sum(i => i.Size);
        public int SelectedCount => Items.Count(i => i.Selected);
        public string Skipped = "";
        public List<OpenApp> Open = new List<OpenApp>();
    }

    public static class JunkInfo
    {
        public static string Title(JunkKind k) => k switch
        {
            JunkKind.Temp => "Temporary Files",
            JunkKind.Browser => "Browser Caches",
            JunkKind.WinCache => "Windows Caches",
            JunkKind.Shader => "Shader Caches",
            JunkKind.Logs => "Crash Reports & Logs",
            JunkKind.AppCache => "App Caches",
            JunkKind.Developer => "Developer Junk",
            JunkKind.System => "System Junk",
            JunkKind.RecycleBin => "Recycle Bin",
            _ => k.ToString(),
        };

        public static string Subtitle(JunkKind k) => k switch
        {
            JunkKind.Temp => "Leftover temp files older than a day",
            JunkKind.Browser => "Cached pages and images (closed browsers only)",
            JunkKind.WinCache => "Internet and app web caches",
            JunkKind.Shader => "DirectX / GPU shaders. Games rebuild them (may stutter once)",
            JunkKind.Logs => "Crash dumps and error reports",
            JunkKind.AppCache => "Adobe, Discord, Spotify, Steam and your other apps",
            JunkKind.Developer => "npm, pip, yarn, NuGet, Gradle, Go caches",
            JunkKind.System => "Windows Update files, system temp, old logs (admin)",
            JunkKind.RecycleBin => "Files already in your Recycle Bin",
            _ => "",
        };

        public static Risk Level(JunkKind k) => k switch { JunkKind.RecycleBin => Risk.Final, JunkKind.Shader => Risk.Care, JunkKind.Developer => Risk.Care, JunkKind.System => Risk.Care, _ => Risk.Safe };

        /// <summary>What you'd notice afterwards.</summary>
        public static string After(JunkKind k) => k switch
        {
            JunkKind.Temp => "Left behind by programs that already finished. You won't notice.",
            JunkKind.Browser => "Sites may load a little slower once. Passwords, cookies and history stay.",
            JunkKind.WinCache => "Windows fills these again by itself. You won't notice.",
            JunkKind.Shader => "Games build them again, so the first launch may stutter.",
            JunkKind.Logs => "You lose old crash reports. Keep them if you're looking into a crash.",
            JunkKind.AppCache => "Apps may open a little slower once. You stay signed in.",
            JunkKind.Developer => "Your next build downloads its packages again, so you need internet.",
            JunkKind.System => "Windows downloads unfinished updates again. Asks for admin once.",
            JunkKind.RecycleBin => "Those files are gone for good. Look inside first.",
            _ => "",
        };

        public static string Glyph(JunkKind k) => k switch

        {
            JunkKind.Temp => "",       // history
            JunkKind.Browser => "",    // globe
            JunkKind.WinCache => "",   // tv/monitor
            JunkKind.Shader => "",     // game
            JunkKind.Logs => "",       // report
            JunkKind.AppCache => "",   // package
            JunkKind.Developer => "",  // code
            JunkKind.System => "",     // system
            JunkKind.RecycleBin => "", // delete
            _ => "",
        };

        public static string[] Colors(JunkKind k) => k switch
        {
            JunkKind.Temp => new[] { "#F59E0B", "#F43F5E" },
            JunkKind.Browser => new[] { "#3B82F6", "#22D3EE" },
            JunkKind.WinCache => new[] { "#8B5CF6", "#3B82F6" },
            JunkKind.Shader => new[] { "#D946EF", "#8B5CF6" },
            JunkKind.Logs => new[] { "#22D3EE", "#3B82F6" },
            JunkKind.AppCache => new[] { "#A78BFA", "#8B5CF6" },
            JunkKind.Developer => new[] { "#10B981", "#22D3EE" },
            JunkKind.System => new[] { "#14B8A6", "#3B82F6" },
            JunkKind.RecycleBin => new[] { "#EC4899", "#F43F5E" },
            _ => new[] { "#8B5CF6", "#EC4899" },
        };
    }

    /// <summary>Knows where Windows and common apps keep throwaway data, and deletes only directly inside those folders.</summary>
    public static class JunkScanner
    {
        static string L(params string[] p) => Path.Combine(new[] { Fs.LocalAppData }.Concat(p).ToArray());
        static string R(params string[] p) => Path.Combine(new[] { Fs.AppData }.Concat(p).ToArray());

        static readonly (string name, string dir, string proc)[] Chromium =
        {
            ("Google Chrome", @"Google\Chrome\User Data", "chrome"),
            ("Microsoft Edge", @"Microsoft\Edge\User Data", "msedge"),
            ("Brave", @"BraveSoftware\Brave-Browser\User Data", "brave"),
            ("Vivaldi", @"Vivaldi\User Data", "vivaldi"),
            ("Chromium", @"Chromium\User Data", "chrome"),
        };

        static string WhatIs(string dir) => AppCaches.Safe.Where(s => s.dir == dir).Select(s => s.what).FirstOrDefault() ?? AppCaches.Pages;

        public static IEnumerable<JunkSource> Sources(JunkKind kind)
        {
            switch (kind)
            {
                case JunkKind.Temp:
                    yield return new JunkSource { Dir = Fs.Temp, MinAgeDays = Math.Max(0, Prefs.Shared.TempAgeDays) };
                    break;
                case JunkKind.Browser:
                    foreach (var (name, dir, proc) in Chromium)
                    {
                        var root = L(dir);
                        if (!Directory.Exists(root)) continue;
                        foreach (var prof in Fs.Children(root).Where(e => e.IsDir && (e.Name == "Default" || e.Name.StartsWith("Profile ") || e.Name == "Guest Profile")))
                            foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\ScriptCache", "DawnGraphiteCache", "DawnWebGPUCache" })
                                yield return new JunkSource { Dir = Path.Combine(prof.Path, c), Processes = new[] { proc }, Label = name, What = WhatIs(c) };
                        yield return new JunkSource { Dir = Path.Combine(root, "ShaderCache"), Processes = new[] { proc }, Label = name, What = AppCaches.Gpu };
                        yield return new JunkSource { Dir = Path.Combine(root, "GrShaderCache"), Processes = new[] { proc }, Label = name, What = AppCaches.Gpu };
                    }
                    foreach (var opera in new[] { @"Opera Software\Opera Stable", @"Opera Software\Opera GX Stable" })
                        foreach (var c in new[] { "Cache", "Code Cache", "GPUCache" })
                            yield return new JunkSource { Dir = Path.Combine(L(opera), c), Processes = new[] { "opera" }, Label = "Opera", What = WhatIs(c) };
                    var ff = L(@"Mozilla\Firefox\Profiles");
                    if (Directory.Exists(ff))
                        foreach (var prof in Fs.Children(ff).Where(e => e.IsDir))
                        {
                            yield return new JunkSource { Dir = Path.Combine(prof.Path, "cache2"), Processes = new[] { "firefox" }, Label = "Firefox", What = AppCaches.Pages };
                            yield return new JunkSource { Dir = Path.Combine(prof.Path, "startupCache"), Processes = new[] { "firefox" }, Label = "Firefox", What = AppCaches.Code };
                        }
                    break;
                case JunkKind.WinCache:
                    yield return new JunkSource { Dir = L(@"Microsoft\Windows\INetCache"), Processes = new string[0] };
                    break;
                case JunkKind.Shader:
                    yield return new JunkSource { Dir = L("D3DSCache") };
                    yield return new JunkSource { Dir = L(@"NVIDIA\DXCache") };
                    yield return new JunkSource { Dir = L(@"NVIDIA\GLCache") };
                    yield return new JunkSource { Dir = L(@"AMD\DxCache") };
                    yield return new JunkSource { Dir = L(@"AMD\DxcCache") };
                    yield return new JunkSource { Dir = L(@"AMD\VkCache") };
                    yield return new JunkSource { Dir = L(@"Intel\ShaderCache") };
                    break;
                case JunkKind.Logs:
                    yield return new JunkSource { Dir = L("CrashDumps"), MinAgeDays = Elevated.DumpKeepDays };
                    yield return new JunkSource { Dir = L(@"Microsoft\Windows\WER\ReportArchive"), MinAgeDays = Elevated.DumpKeepDays };
                    yield return new JunkSource { Dir = L(@"Microsoft\Windows\WER\ReportQueue"), MinAgeDays = Elevated.DumpKeepDays };
                    yield return new JunkSource { Dir = L(@"Microsoft\Windows\WER\Temp") };
                    yield return new JunkSource { Dir = L(@"Microsoft\CLR_v4.0\UsageLogs") };
                    break;
                case JunkKind.AppCache:
                    foreach (var s in AppCaches.Find()) yield return s;
                    foreach (var c in new[] { "CachedData", "CachedExtensionVSIXs" })
                        yield return new JunkSource { Dir = R("Code", c), Processes = new[] { "Code" }, Label = "VS Code", What = c == "CachedData" ? AppCaches.Code : "Extension installers" };
                    yield return new JunkSource { Dir = L(@"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache"), Processes = new[] { "ms-teams" }, Label = "Teams", What = AppCaches.Pages };
                    yield return new JunkSource { Dir = L(@"Spotify\Data"), Processes = new[] { "Spotify" }, Label = "Spotify", What = "Streamed music" };
                    foreach (var c in new[] { "Cache", "Cache2" })
                        yield return new JunkSource { Dir = L(@"Adobe\CameraRaw", c), Processes = new[] { "Photoshop", "Lightroom", "Adobe Bridge", "Illustrator" }, Label = "Adobe Creative Cloud", What = "Camera Raw previews" };
                    foreach (var c in new[] { "Media Cache", "Media Cache Files", "Peak Files" })
                        yield return new JunkSource { Dir = R(@"Adobe\Common", c), Processes = new[] { "Adobe Premiere Pro", "AfterFX", "Adobe Media Encoder", "Adobe Audition", "Adobe Character Animator" }, Label = "Adobe Creative Cloud", What = "Video previews" };
                    break;
                case JunkKind.Developer:
                    yield return new JunkSource { Dir = L("npm-cache"), Whole = true, Processes = new[] { "node" } };
                    yield return new JunkSource { Dir = L(@"pip\cache"), Whole = true, Processes = new[] { "pip", "python" } };
                    yield return new JunkSource { Dir = L(@"Yarn\Cache"), Whole = true, Processes = new[] { "node" } };
                    yield return new JunkSource { Dir = L(@"NuGet\v3-cache"), Whole = true, Processes = new[] { "dotnet", "devenv", "MSBuild" } };
                    yield return new JunkSource { Dir = L(@"NuGet\plugins-cache"), Whole = true, Processes = new[] { "dotnet", "devenv", "MSBuild" } };
                    yield return new JunkSource { Dir = L("go-build"), Whole = true, Processes = new[] { "go" } };
                    yield return new JunkSource { Dir = Path.Combine(Fs.Home, @".gradle\caches"), Whole = true, Processes = new[] { "java", "studio64" } };
                    break;
                case JunkKind.System:
                    foreach (var (id, dir, age) in Elevated.SystemJunkDirs())
                        yield return new JunkSource { Dir = dir, SystemId = id, MinAgeDays = age };
                    break;
            }
        }

        /// <summary>All folders junk may be deleted from, for the safety check at delete time.</summary>
        static HashSet<string> AllowedParents()
        {
            var set = new HashSet<string>();
            foreach (JunkKind k in Enum.GetValues(typeof(JunkKind)))
                foreach (var s in Sources(k))
                    set.Add(Fs.Norm(s.Whole ? Path.GetDirectoryName(s.Dir) : s.Dir));
            return set;
        }

        public static List<FileItem> Scan(JunkKind kind, HashSet<string> running, out string skipped, List<OpenApp> open = null)
        {
            skipped = "";
            var outp = new List<FileItem>();
            if (kind == JunkKind.RecycleBin)
            {
                var (size, count) = Fs.RecycleBinInfo();
                if (size > 0) outp.Add(new FileItem("Recycle Bin", size, true, Fmt.Plural((int)count, "item")) { Name = "Recycle Bin" });
                return outp;
            }
            var skippedApps = new HashSet<string>(); var inUse = new Dictionary<string, bool>();
            var me = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
            foreach (var src in Sources(kind))
            {
                if (!Directory.Exists(src.Dir)) continue;
                bool busy = src.Processes.Any(p => running.Contains(p));
                if (!busy && src.Profile != null && !inUse.TryGetValue(src.Profile, out busy)) inUse[src.Profile] = busy = AppCaches.InUse(src.Profile);
                if (busy)
                {
                    if (string.IsNullOrEmpty(src.Label)) continue;
                    skippedApps.Add(src.Label); if (open == null) continue;
                    var o = open.FirstOrDefault(x => x.Label == src.Label); if (o == null) open.Add(o = new OpenApp { Label = src.Label });
                    o.Size += Fs.Size(src.Dir); o.Processes = o.Processes.Union(src.Processes).ToArray(); continue;
                }
                var cutoff = DateTime.Now.AddDays(-src.MinAgeDays);
                IEnumerable<Entry> candidates = src.Whole
                    ? new[] { new Entry { Path = src.Dir, Name = Path.GetFileName(src.Dir), IsDir = true, Modified = Fs.Modified(src.Dir) } }
                    : Fs.Children(src.Dir);
                foreach (var e in candidates)
                {
                    if (e.IsReparse) continue;
                    if (e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (e.Name.IndexOf("Super PC", StringComparison.OrdinalIgnoreCase) >= 0 || e.Name.StartsWith(me, StringComparison.OrdinalIgnoreCase)) continue;
                    if (src.MinAgeDays > 0 && e.Modified > cutoff) continue;
                    if (src.SystemId == "logs" && !(e.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".cab", StringComparison.OrdinalIgnoreCase))) continue;
                    if (Prefs.Shared.IsExcluded(e.Path)) continue;
                    long s = e.IsDir ? Fs.Size(e.Path) : e.Size;
                    if (s <= 0) continue;
                    var it = new FileItem(e.Path, s, AppCaches.Wanted(src)) { Modified = e.Modified, Tag = src };
                    if (!string.IsNullOrEmpty(src.Label)) it.Note = src.Label;
                    outp.Add(it);
                }
            }
            if (skippedApps.Count > 0) skipped = "Skipped while open: " + string.Join(", ", skippedApps.OrderBy(x => x));
            return outp.OrderByDescending(i => i.Size).ToList();
        }

        /// <summary>Deletes one junk item for good, only if it sits directly in a known junk folder and isn't on the ignore list.
        /// Returns the bytes left behind (files in use).</summary>
        public static long Remove(FileItem item, HashSet<string> allowed = null)
        {
            allowed ??= AllowedParents();
            var parent = Fs.Norm(Path.GetDirectoryName(item.Path.TrimEnd('\\')) ?? "");
            if (!allowed.Contains(parent) || Prefs.Shared.IsExcluded(item.Path)) return item.Size;
            return Fs.DeleteTree(item.Path);
        }

        public static HashSet<string> Allowed() => AllowedParents();
    }
}
