using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using SuperPC.Core;

namespace SuperPC.Models
{
    public sealed class AppEntry
    {
        public string Name, Version = "", Publisher = "", InstallLocation = "", Icon = "", Uninstall = "", QuietUninstall = "";
        public string RegHive, RegKey; // where the uninstall entry lives ("HKLM"/"HKCU", key path)
        public long Size;
        public DateTime Installed;
        public bool IsStore;
        public string PackageFullName, PackageFamily;
        public bool Selected;
        public bool Machine => RegHive == "HKLM";
        public List<FileItem> Leftovers = new List<FileItem>();
        public string Id => IsStore ? "store:" + PackageFullName : RegHive + "\\" + RegKey;
    }

    public sealed class UpdateEntry
    {
        public string Name, Id, Version, Available, Source;
        public bool Selected = true;
    }

    public static class AppScanner
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        const string UninstallKey32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<AppEntry> ScanDesktop()
        {
            var list = new List<AppEntry>();
            void Read(RegistryKey hive, string hiveName, string path)
            {
                try
                {
                    using var root = hive.OpenSubKey(path);
                    if (root == null) return;
                    foreach (var sub in root.GetSubKeyNames())
                    {
                        try
                        {
                            using var k = root.OpenSubKey(sub);
                            var name = (k.GetValue("DisplayName") as string)?.Trim();
                            if (string.IsNullOrEmpty(name)) continue;
                            if (k.GetValue("SystemComponent") is int sc && sc == 1) continue;
                            if (k.GetValue("ParentKeyName") != null) continue;
                            var rt = k.GetValue("ReleaseType") as string ?? "";
                            if (rt.Contains("Update") || rt.Contains("Hotfix")) continue;
                            var un = k.GetValue("UninstallString") as string ?? "";
                            if (string.IsNullOrEmpty(un)) continue;
                            var e = new AppEntry
                            {
                                Name = name, Version = k.GetValue("DisplayVersion") as string ?? "", Publisher = (k.GetValue("Publisher") as string ?? "").Trim(),
                                InstallLocation = (k.GetValue("InstallLocation") as string ?? "").Trim().Trim('"'), Icon = k.GetValue("DisplayIcon") as string ?? "",
                                Uninstall = un, QuietUninstall = k.GetValue("QuietUninstallString") as string ?? "", RegHive = hiveName, RegKey = path + "\\" + sub,
                            };
                            if (k.GetValue("EstimatedSize") is int kb && kb > 0) e.Size = (long)kb * 1024;
                            if (k.GetValue("InstallDate") is string d && d.Length == 8 && DateTime.TryParseExact(d, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var dt)) e.Installed = dt;
                            list.Add(e);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            Read(Registry.LocalMachine, "HKLM", UninstallKey);
            Read(Registry.LocalMachine, "HKLM", UninstallKey32);
            Read(Registry.CurrentUser, "HKCU", UninstallKey);
            // de-duplicate (same app registered for 32 and 64 bit)
            return list.GroupBy(a => (a.Name + "|" + a.Version).ToLowerInvariant()).Select(g => g.First())
                       .OrderByDescending(a => a.Size).ThenBy(a => a.Name).ToList();
        }

        /// <summary>Microsoft Store / AppX apps for this user (not frameworks or system parts).</summary>
        public static List<AppEntry> ScanStore()
        {
            var list = new List<AppEntry>();
            var ps = Sys.SystemTool(@"WindowsPowerShell\v1.0\powershell.exe");
            var cmd = "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-AppxPackage | Where-Object { -not $_.IsFramework -and $_.SignatureKind -eq 'Store' -and -not $_.NonRemovable } | ForEach-Object { $_.Name + '|' + $_.PackageFullName + '|' + $_.PackageFamilyName + '|' + $_.Version + '|' + $_.InstallLocation + '|' + $_.Publisher }\"";
            var (code, output) = Sys.Run(ps, cmd, 60000);
            if (code != 0) return list;
            foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = line.Split('|');
                if (p.Length < 6) continue;
                var e = new AppEntry { IsStore = true, Name = Pretty(p[0]), PackageFullName = p[1], PackageFamily = p[2], Version = p[3], InstallLocation = p[4], Publisher = PublisherName(p[5]) };
                e.Icon = StoreLogo(e.InstallLocation);
                var data = Path.Combine(Fs.LocalAppData, "Packages", e.PackageFamily);
                e.Size = (Directory.Exists(e.InstallLocation) ? Fs.Size(e.InstallLocation) : 0) + (Directory.Exists(data) ? Fs.Size(data) : 0);
                list.Add(e);
            }
            return list.OrderByDescending(a => a.Size).ToList();
        }

        static string Pretty(string pkg)
        {
            var n = pkg;
            int dot = n.LastIndexOf('.');
            if (dot > 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            return Regex.Replace(n, "([a-z])([A-Z])", "$1 $2");
        }

        static string PublisherName(string dn)
        {
            var m = Regex.Match(dn ?? "", @"CN=([^,]+)");
            return m.Success ? m.Groups[1].Value.Trim('"') : "";
        }

        static string StoreLogo(string loc)
        {
            try
            {
                var manifest = Path.Combine(loc, "AppxManifest.xml");
                if (!File.Exists(manifest)) return "";
                var m = Regex.Match(File.ReadAllText(manifest), @"<Logo>([^<]+)</Logo>");
                if (!m.Success) return "";
                var rel = m.Groups[1].Value;
                var full = Path.Combine(loc, rel);
                if (File.Exists(full)) return full;
                var dir = Path.GetDirectoryName(full); var bn = Path.GetFileNameWithoutExtension(full);
                if (Directory.Exists(dir))
                    return Directory.GetFiles(dir, bn + "*.png").OrderBy(f => f.Contains("scale-100") ? 0 : f.Contains("targetsize") ? 2 : 1).FirstOrDefault() ?? "";
            }
            catch { }
            return "";
        }

        /// <summary>Measures apps whose installer didn't report a size.</summary>
        public static void FillSizes(List<AppEntry> apps)
        {
            Parallel.ForEach(apps.Where(a => a.Size == 0 && !string.IsNullOrEmpty(a.InstallLocation) && Directory.Exists(a.InstallLocation)
                                             && !IsTooBroad(a.InstallLocation)), new ParallelOptions { MaxDegreeOfParallelism = 4 },
                a => a.Size = Fs.Size(a.InstallLocation));
        }

        static bool IsTooBroad(string p)
        {
            var n = Fs.Norm(p);
            return new[] { Fs.ProgramFiles, Fs.ProgramFilesX86, Fs.ProgramData, Fs.AppData, Fs.LocalAppData, Fs.Windows, Fs.Home, Sys.SystemDrive }
                .Where(x => !string.IsNullOrEmpty(x)).Any(x => Fs.Norm(x) == n) || n.Length <= 3;
        }

        // ---------------- leftovers ----------------
        static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "windows", "common files", "google", "mozilla", "apple", "intel", "amd", "nvidia", "nvidia corporation", "adobe", "temp", "programs",
            "packages", "microsoft corporation", "installer", "updates", "update", "app", "apps", "data", "cache", "tools", "bin", "lib", "system", "x64", "x86",
            "default", "user", "users", "public", "steam", "steamapps", "jetbrains", "oracle", "java", "python", "node", "npm", "dotnet", "package cache",
        };

        public static string Normalize(string name)
        {
            var n = Regex.Replace(name ?? "", @"\(.*?\)|\[.*?\]", " ");
            n = Regex.Replace(n, @"\b(v?\d+(\.\d+)+|x64|x86|64-bit|32-bit|amd64|arm64)\b", " ", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\s+", " ").Trim(' ', '-', '_', '.');
            return n;
        }

        static string CleanPublisher(string p)
        {
            var n = Regex.Replace(p ?? "", @",?\s*(Inc\.?|LLC|Ltd\.?|GmbH|Corporation|Corp\.?|Co\.|S\.A\.|B\.V\.|Limited|AB)$", "", RegexOptions.IgnoreCase);
            return n.Trim(' ', ',', '.');
        }

        /// <summary>Finds files, folders and registry keys an app leaves behind. Conservative on purpose: only exact name matches in the
        /// places apps normally write to, never generic names, and never anything another installed app is using.</summary>
        public static List<FileItem> FindLeftovers(AppEntry app, List<AppEntry> others)
        {
            var found = new Dictionary<string, FileItem>(StringComparer.OrdinalIgnoreCase);
            if (app.IsStore)
            {
                var data = Path.Combine(Fs.LocalAppData, "Packages", app.PackageFamily ?? "");
                if (!string.IsNullOrEmpty(app.PackageFamily) && Directory.Exists(data)) found[data] = new FileItem(data, Fs.Size(data), true, "App data");
                return found.Values.ToList();
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddName(string n) { n = Normalize(n); if (n.Length >= 3 && !Generic.Contains(n)) names.Add(n); }
            AddName(app.Name);
            var nameNoPub = app.Name;
            var pub = CleanPublisher(app.Publisher);
            if (!string.IsNullOrEmpty(pub) && app.Name.StartsWith(pub + " ", StringComparison.OrdinalIgnoreCase)) AddName(app.Name.Substring(pub.Length + 1));
            if (!string.IsNullOrEmpty(app.InstallLocation) && !IsTooBroad(app.InstallLocation)) AddName(Path.GetFileName(app.InstallLocation.TrimEnd('\\')));
            if (names.Count == 0) return new List<FileItem>();

            // anything another installed app lives in is off limits
            var otherLocs = others.Where(o => o != app && !string.IsNullOrEmpty(o.InstallLocation)).Select(o => Fs.Norm(o.InstallLocation)).ToList();
            var otherNames = new HashSet<string>(others.Where(o => o != app).Select(o => Normalize(o.Name)), StringComparer.OrdinalIgnoreCase);
            bool Shared(string p)
            {
                var n = Fs.Norm(p);
                return otherLocs.Any(o => o == n || o.StartsWith(n + "\\") || n.StartsWith(o + "\\"));
            }

            void Consider(string path, string note)
            {
                if (found.ContainsKey(path) || !Fs.Exists(path) || Shared(path) || IsTooBroad(path)) return;
                try { if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return; } catch { return; }
                found[path] = new FileItem(path, Fs.Size(path), true, note);
            }

            if (!string.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation) && !IsTooBroad(app.InstallLocation))
                Consider(app.InstallLocation.TrimEnd('\\'), "Install folder");

            var bases = new[]
            {
                (Fs.ProgramFiles, "Program files"), (Fs.ProgramFilesX86, "Program files"), (Fs.AppData, "Settings"),
                (Fs.LocalAppData, "Local data"), (Path.Combine(Fs.LocalAppData, "Programs"), "Program files"), (Fs.ProgramData, "Shared data"),
            };
            var pubs = new List<string>();
            if (!string.IsNullOrEmpty(pub) && pub.Length >= 3 && !Generic.Contains(pub)) pubs.Add(pub);
            if (!string.IsNullOrEmpty(app.Publisher) && app.Publisher != pub && !Generic.Contains(app.Publisher)) pubs.Add(app.Publisher.Trim());
            foreach (var (b, note) in bases)
            {
                if (string.IsNullOrEmpty(b)) continue;
                foreach (var n in names)
                {
                    if (otherNames.Contains(n)) continue;
                    Consider(Path.Combine(b, n), note);
                    foreach (var p in pubs) Consider(Path.Combine(b, p, n), note);
                }
            }
            // Start menu shortcuts
            foreach (var sm in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
                foreach (var n in names)
                {
                    if (otherNames.Contains(n)) continue;
                    Consider(Path.Combine(sm, n), "Start menu");
                    Consider(Path.Combine(sm, n + ".lnk"), "Start menu");
                }
            // Desktop shortcuts pointing into the install folder
            if (!string.IsNullOrEmpty(app.InstallLocation) && !IsTooBroad(app.InstallLocation))
                foreach (var desk in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) })
                    if (Directory.Exists(desk))
                        foreach (var l in Directory.GetFiles(desk, "*.lnk"))
                        {
                            var t = Startup.ShortcutTarget(l);
                            if (!string.IsNullOrEmpty(t) && Fs.IsInside(t, app.InstallLocation)) Consider(l, "Desktop shortcut");
                        }

            // registry: HKCU\Software\<Publisher>\<Name>, HKCU\Software\<Name>, and the HKLM equivalents
            bool isMs = (app.Publisher ?? "").StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);
            if (!isMs)
                foreach (var n in names)
                {
                    if (otherNames.Contains(n)) continue;
                    var keys = new List<string> { @"Software\" + n };
                    foreach (var p in pubs) keys.Add($@"Software\{p}\{n}");
                    foreach (var k in keys)
                    {
                        RegLeftover(Registry.CurrentUser, "HKCU", k, found);
                        RegLeftover(Registry.LocalMachine, "HKLM", k.Replace("Software\\", "SOFTWARE\\"), found);
                        RegLeftover(Registry.LocalMachine, "HKLM", k.Replace("Software\\", @"SOFTWARE\WOW6432Node\"), found);
                    }
                }
            return found.Values.OrderByDescending(f => f.Size).ToList();
        }

        static void RegLeftover(RegistryKey hive, string hiveName, string key, Dictionary<string, FileItem> found)
        {
            try
            {
                using var k = hive.OpenSubKey(key);
                if (k == null) return;
                var full = hiveName + "\\" + key;
                if (hiveName == "HKLM" && !Elevated.AllowedRegKey(key)) return;
                found[full] = new FileItem(full, 0, true, "Registry key") { Name = full };
            }
            catch { }
        }

        public static bool IsRegistryItem(FileItem f) => f.Path.StartsWith("HKCU\\") || f.Path.StartsWith("HKLM\\");

        // ---------------- uninstall ----------------
        /// <summary>Starts the app's own uninstaller and waits for it (and any copy it spawns) to finish.</summary>
        public static async Task<bool> RunUninstaller(AppEntry a)
        {
            if (a.IsStore)
            {
                if (!Regex.IsMatch(a.PackageFullName ?? "", @"^[A-Za-z0-9._~+\-]+$")) return false;
                var ps = Sys.SystemTool(@"WindowsPowerShell\v1.0\powershell.exe");
                var r = await Task.Run(() => Sys.Run(ps, $"-NoProfile -NonInteractive -Command \"Remove-AppxPackage -Package '{a.PackageFullName}'\"", 300000));
                return r.code == 0;
            }
            var (exe, args) = SplitCommand(a.Uninstall);
            if (string.IsNullOrEmpty(exe)) return false;
            if (Path.GetFileName(exe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
            {
                var g = Regex.Match(args, @"\{[0-9A-Fa-f\-]{36}\}");
                if (!g.Success) return false;
                exe = Sys.SystemTool("msiexec.exe");
                args = "/X" + g.Value;
            }
            else if (!File.Exists(exe)) return false;

            var started = DateTime.Now;
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
                if (p != null) await Task.Run(() => p.WaitForExit());
            }
            catch (System.ComponentModel.Win32Exception) { return false; } // UAC cancelled
            // Many uninstallers copy themselves to %TEMP% and relaunch (Inno Setup, NSIS). Wait for those too.
            await Task.Run(() =>
            {
                var until = DateTime.Now.AddMinutes(15);
                while (DateTime.Now < until)
                {
                    bool running = false;
                    foreach (var pr in Process.GetProcesses())
                    {
                        try
                        {
                            var n = pr.ProcessName.ToLowerInvariant();
                            if ((n.StartsWith("au_") || n.StartsWith("un_a") || n.StartsWith("unins") || n.Contains("uninst") || n == "msiexec" && pr.StartTime > started) && pr.StartTime >= started.AddSeconds(-2))
                            { running = true; }
                        }
                        catch { }
                        finally { pr.Dispose(); }
                        if (running) break;
                    }
                    if (!running) break;
                    System.Threading.Thread.Sleep(1000);
                }
            });
            return !StillInstalled(a);
        }

        public static bool StillInstalled(AppEntry a)
        {
            if (a.IsStore) return false;
            try { using var k = (a.Machine ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(a.RegKey); return k != null; } catch { return false; }
        }

        public static (string exe, string args) SplitCommand(string cmd)
        {
            cmd = Environment.ExpandEnvironmentVariables((cmd ?? "").Trim());
            if (cmd.StartsWith("\""))
            {
                int e = cmd.IndexOf('"', 1);
                if (e > 0) return (cmd.Substring(1, e - 1), cmd.Substring(e + 1).Trim());
            }
            int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (i > 0) return (cmd.Substring(0, i + 4), cmd.Substring(i + 4).Trim());
            var sp = cmd.IndexOf(' ');
            return sp > 0 ? (cmd.Substring(0, sp), cmd.Substring(sp + 1)) : (cmd, "");
        }

        /// <summary>Removes leftovers: files to the Recycle Bin, registry keys exported to a .reg backup first.
        /// Protected places go through the elevated helper, which re-checks every path.</summary>
        public static async Task<(int removed, int failed)> RemoveLeftovers(IEnumerable<FileItem> items)
        {
            int removed = 0, failed = 0;
            var user = new List<string>(); var admin = new List<string>(); var adminKeys = new List<string>();
            foreach (var f in items.Where(i => i.Selected))
            {
                if (f.Path.StartsWith("HKCU\\"))
                {
                    var key = f.Path.Substring(5);
                    Elevated.ExportKey(f.Path);
                    try { Registry.CurrentUser.DeleteSubKeyTree(key, false); removed++; } catch { failed++; }
                }
                else if (f.Path.StartsWith("HKLM\\")) adminKeys.Add(f.Path.Substring(5));
                else if (NeedsAdmin(f.Path)) admin.Add(f.Path);
                else user.Add(f.Path);
            }
            var fu = await Task.Run(() => Fs.Recycle(user));
            removed += user.Count - fu.Count; failed += fu.Count;
            if (admin.Count > 0)
            {
                await Elevated.RunBatchedAsync("recycle", admin);
                int left = admin.Count(Fs.Exists); removed += admin.Count - left; failed += left;
            }
            if (adminKeys.Count > 0)
            {
                await Elevated.RunBatchedAsync("reg-delete", adminKeys);
                int left = adminKeys.Count(k => { try { using var x = Registry.LocalMachine.OpenSubKey(k); return x != null; } catch { return false; } });
                removed += adminKeys.Count - left; failed += left;
            }
            return (removed, failed);
        }

        static bool NeedsAdmin(string p) =>
            Fs.IsInside(p, Fs.ProgramFiles) || (!string.IsNullOrEmpty(Fs.ProgramFilesX86) && Fs.IsInside(p, Fs.ProgramFilesX86)) || Fs.IsInside(p, Fs.ProgramData);

        /// <summary>Finds the installed app a dropped .exe or shortcut belongs to.</summary>
        public static AppEntry Match(string dropped, List<AppEntry> apps)
        {
            var target = dropped.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? Startup.ShortcutTarget(dropped) : dropped;
            if (string.IsNullOrEmpty(target)) return null;
            var byLoc = apps.Where(a => !string.IsNullOrEmpty(a.InstallLocation) && !IsTooBroad(a.InstallLocation) && (Fs.IsInside(target, a.InstallLocation)))
                            .OrderByDescending(a => a.InstallLocation.Length).FirstOrDefault();
            if (byLoc != null) return byLoc;
            var dir = Path.GetFileName(Path.GetDirectoryName(target) ?? "");
            return apps.FirstOrDefault(a => Normalize(a.Name).Equals(Normalize(dir), StringComparison.OrdinalIgnoreCase))
                ?? apps.FirstOrDefault(a => !string.IsNullOrEmpty(a.Icon) && Fs.Norm(Startup.ExeFromCommand(a.Icon.Split(',')[0])) == Fs.Norm(target));
        }

        // ---------------- empty leftover folders ----------------
        /// <summary>Top-level folders in AppData / ProgramData / Program Files that contain no files at all — typical uninstall leftovers.</summary>
        public static List<FileItem> EmptyFolders()
        {
            var outp = new List<FileItem>();
            foreach (var b in new[] { Fs.AppData, Fs.LocalAppData, Path.Combine(Fs.LocalAppData, "Programs"), Fs.ProgramData, Fs.ProgramFiles, Fs.ProgramFilesX86 })
            {
                if (string.IsNullOrEmpty(b) || !Directory.Exists(b)) continue;
                foreach (var e in Fs.Children(b))
                {
                    if (!e.IsDir || e.IsReparse || Generic.Contains(e.Name) || e.Name.StartsWith(".") || e.Name.Equals("Packages", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((e.Attributes & (int)FileAttributes.Hidden) != 0 || (e.Attributes & (int)FileAttributes.System) != 0) continue;
                    if (IsEmptyTree(e.Path, 0)) outp.Add(new FileItem(e.Path, 0, true, "Empty folder"));
                }
            }
            return outp;
        }

        static bool IsEmptyTree(string dir, int depth)
        {
            if (depth > 6) return false;
            var kids = Fs.Children(dir);
            // Folders we can't read look empty too: those are skipped by requiring a readable listing.
            try { Directory.GetFileSystemEntries(dir); } catch { return false; }
            foreach (var k in kids)
            {
                if (!k.IsDir || k.IsReparse) return false;
                if (!IsEmptyTree(k.Path, depth + 1)) return false;
            }
            return true;
        }

        // ---------------- updates (winget) ----------------
        public static string Winget
        {
            get
            {
                var p = Path.Combine(Fs.LocalAppData, @"Microsoft\WindowsApps\winget.exe");
                return File.Exists(p) ? p : null;
            }
        }

        public static List<UpdateEntry> ScanUpdates(out string error)
        {
            error = null;
            var list = new List<UpdateEntry>();
            var wg = Winget;
            if (wg == null) { error = "App Installer (winget) isn't installed. Get it from the Microsoft Store to update apps."; return list; }
            var (code, output) = Sys.Run(wg, "upgrade --include-unknown --accept-source-agreements --disable-interactivity", 180000);
            var lines = output.Replace("\r", "").Split('\n').Select(l => l.Contains("\b") ? l.Substring(l.LastIndexOf('\b') + 1) : l).ToList();
            int h = lines.FindIndex(l => Regex.IsMatch(l, @"^\s*Name\s+Id\s+Version\s+Available"));
            if (h < 0) { if (!output.Contains("No installed package")) error = code == 0 ? null : "winget couldn't check for updates right now."; return list; }
            var header = lines[h].TrimStart('﻿', ' ');
            int lead = lines[h].Length - header.Length;
            int cId = lines[h].IndexOf(" Id", StringComparison.Ordinal) + 1, cVer = lines[h].IndexOf(" Version", StringComparison.Ordinal) + 1,
                cAv = lines[h].IndexOf(" Available", StringComparison.Ordinal) + 1, cSrc = lines[h].IndexOf(" Source", StringComparison.Ordinal) + 1;
            for (int i = h + 2; i < lines.Count; i++)
            {
                var l = lines[i];
                if (string.IsNullOrWhiteSpace(l) || l.Length < cAv || Regex.IsMatch(l, @"^\d+ upgrades? available") || l.StartsWith("The following")) { if (l.StartsWith("The following")) break; continue; }
                // Names can hold wide characters, which shift columns; re-anchor on the Id column by splitting from the right.
                string Col(int a, int b) => a < l.Length ? l.Substring(a, Math.Max(0, Math.Min(b, l.Length) - a)).Trim() : "";
                var name = Col(0, cId); var id = Col(cId, cVer); var ver = Col(cVer, cAv);
                var av = cSrc > 0 ? Col(cAv, cSrc) : Col(cAv, l.Length); var src = cSrc > 0 ? Col(cSrc, l.Length) : "";
                var tokens = Regex.Split(l.Trim(), @"\s{1,}");
                if (tokens.Length >= 4 && (!Regex.IsMatch(id, @"^[\w.\-+]+$") || id.Contains(" ")))
                {
                    // fallback: last tokens are [Id, Version, Available, Source]
                    int n = tokens.Length; bool hasSrc = cSrc > 0;
                    src = hasSrc ? tokens[n - 1] : ""; av = tokens[n - (hasSrc ? 2 : 1)]; ver = tokens[n - (hasSrc ? 3 : 2)]; id = tokens[n - (hasSrc ? 4 : 3)];
                    name = string.Join(" ", tokens.Take(n - (hasSrc ? 4 : 3)));
                }
                if (!Regex.IsMatch(id, @"^[\w.\-+]+$")) continue;
                if (Prefs.Shared.SkippedUpdates.Contains(id)) continue;
                list.Add(new UpdateEntry { Name = name.TrimEnd('…'), Id = id, Version = ver, Available = av, Source = src });
            }
            return list;
        }

        public static async Task<bool> Update(UpdateEntry u)
        {
            var wg = Winget;
            if (wg == null || !Regex.IsMatch(u.Id ?? "", @"^[\w.\-+]+$")) return false;
            var r = await Task.Run(() => Sys.Run(wg, $"upgrade --id \"{u.Id}\" -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", 1800000));
            return r.code == 0;
        }
    }
}
