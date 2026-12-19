using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using SuperPC.Core;

namespace SuperPC.Models
{
    public sealed class DupGroup
    {
        public long Size;
        public List<FileItem> Items = new List<FileItem>();
        public long Wasted => Size * (Items.Count - 1);
    }

    /// <summary>Large & old files, duplicates, old installers and empty folders in your own folders.
    /// Online-only OneDrive files are skipped so a scan never downloads anything.</summary>
    public static class ClutterScanner
    {
        static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "AppData", "node_modules", ".git", "$RECYCLE.BIN", "System Volume Information", "Application Data", "Local Settings", ".nuget", ".gradle", ".vscode", ".cache", "venv", ".venv", "__pycache__" };

        public static List<string> Roots()
        {
            var roots = new List<string>();
            foreach (var e in Fs.Children(Fs.Home))
            {
                if (!e.IsDir || e.IsReparse || e.Name.StartsWith(".") || SkipDirs.Contains(e.Name)) continue;
                if ((e.Attributes & (int)FileAttributes.Hidden) != 0 || (e.Attributes & (int)FileAttributes.System) != 0) continue;
                roots.Add(e.Path);
            }
            var dl = Fs.Downloads;
            if (!roots.Any(r => Fs.Norm(r) == Fs.Norm(dl) || Fs.IsInside(dl, r)) && Directory.Exists(dl)) roots.Add(dl);
            return roots.Where(r => !Prefs.Shared.IsExcluded(r)).ToList();
        }

        static IEnumerable<Entry> Files(CancellationToken ct)
        {
            foreach (var r in Roots())
                foreach (var e in Fs.Walk(r, d => !SkipDirs.Contains(d.Name) && !d.Name.StartsWith(".") && (d.Attributes & (int)FileAttributes.System) == 0 && !Prefs.Shared.IsExcluded(d.Path), ct))
                {
                    if (e.IsCloudOnly) continue;
                    yield return e;
                }
        }

        public static List<FileItem> Large(CancellationToken ct = default)
        {
            long min = (long)Prefs.Shared.LargeFileMB * 1000 * 1000;
            var yearAgo = DateTime.Now.AddYears(-1);
            return Files(ct).Where(e => e.Size >= min)
                .Select(e => new FileItem(e.Path, e.Size, false, e.Modified < yearAgo ? "Not changed in over a year" : "") { Modified = e.Modified })
                .OrderByDescending(f => f.Size).Take(400).ToList();
        }

        static readonly string[] InstallerExt = { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".iso", ".img" };

        public static List<FileItem> Installers()
        {
            var dl = Fs.Downloads;
            if (!Directory.Exists(dl)) return new List<FileItem>();
            var cutoff = DateTime.Now.AddDays(-Prefs.Shared.InstallerAgeDays);
            return Fs.Walk(dl, d => !d.Name.StartsWith("."))
                .Where(e => !e.IsCloudOnly && InstallerExt.Contains(Path.GetExtension(e.Name).ToLowerInvariant()) && e.Modified < cutoff)
                .Select(e => new FileItem(e.Path, e.Size, true, "Downloaded " + Fmt.Ago(e.Modified)) { Modified = e.Modified })
                .OrderByDescending(f => f.Size).ToList();
        }

        /// <summary>Same size → same first & last 64 KB → same full SHA-256. Keeps the oldest copy unticked.</summary>
        public static List<DupGroup> Duplicates(CancellationToken ct = default, Action<string> progress = null)
        {
            var bySize = new Dictionary<long, List<Entry>>();
            foreach (var e in Files(ct))
            {
                if (e.Size < 1_000_000) continue;
                if (!bySize.TryGetValue(e.Size, out var l)) bySize[e.Size] = l = new List<Entry>();
                l.Add(e);
            }
            var groups = new ConcurrentBag<DupGroup>();
            var candidates = bySize.Where(kv => kv.Value.Count > 1).ToList();
            int done = 0;
            Parallel.ForEach(candidates, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct }, kv =>
            {
                Interlocked.Increment(ref done);
                progress?.Invoke($"Comparing {done} of {candidates.Count} sizes");
                foreach (var quick in kv.Value.GroupBy(e => QuickHash(e.Path)).Where(g => g.Key != null && g.Count() > 1))
                    foreach (var full in quick.GroupBy(e => FullHash(e.Path)).Where(g => g.Key != null && g.Count() > 1))
                    {
                        var items = full.OrderBy(e => e.Modified).Select((e, i) => new FileItem(e.Path, e.Size, i > 0, i == 0 ? "Oldest copy — kept" : "") { Modified = e.Modified }).ToList();
                        groups.Add(new DupGroup { Size = kv.Key, Items = items });
                    }
            });
            return groups.OrderByDescending(g => g.Wasted).Take(300).ToList();
        }

        static string QuickHash(string p)
        {
            try
            {
                using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
                var buf = new byte[65536 * 2];
                int n = fs.Read(buf, 0, 65536);
                if (fs.Length > 131072) { fs.Seek(-65536, SeekOrigin.End); n += fs.Read(buf, n, 65536); }
                using var sha = SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(buf, 0, n));
            }
            catch { return null; }
        }

        static string FullHash(string p)
        {
            try
            {
                using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
                using var sha = SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(fs));
            }
            catch { return null; }
        }

        public static List<FileItem> EmptyFolders(CancellationToken ct = default)
        {
            var outp = new List<FileItem>();
            foreach (var r in Roots())
                Empty(r, outp, ct, 0);
            return outp.Take(500).ToList();
        }

        static bool Empty(string dir, List<FileItem> outp, CancellationToken ct, int depth)
        {
            if (ct.IsCancellationRequested || depth > 25) return false;
            var kids = Fs.Children(dir);
            bool allEmpty = true;
            var emptyKids = new List<string>();
            foreach (var k in kids)
            {
                if (k.IsReparse) { allEmpty = false; continue; }
                if (!k.IsDir) { allEmpty = false; continue; }
                if (SkipDirs.Contains(k.Name) || k.Name.StartsWith(".") || (k.Attributes & (int)FileAttributes.System) != 0) { allEmpty = false; continue; }
                if (Empty(k.Path, outp, ct, depth + 1)) emptyKids.Add(k.Path); else allEmpty = false;
            }
            if (allEmpty && depth > 0) return true; // the parent will report it
            foreach (var e in emptyKids) outp.Add(new FileItem(e, 0, true, "Empty folder"));
            return false;
        }
    }

    // ---------------- Space Lens ----------------
    public sealed class LensNode
    {
        public string Name, Path;
        public long Size;
        public bool IsDir;
        public List<LensNode> Children;
        public int FileCount;
    }

    public static class Lens
    {
        /// <summary>Builds a size tree, measuring top-level folders in parallel. Never follows junctions.</summary>
        public static LensNode Scan(string root, CancellationToken ct, Action<long> progress = null)
        {
            long seen = 0;
            LensNode Build(string path, string name, int depth)
            {
                var node = new LensNode { Name = name, Path = path, IsDir = true, Children = new List<LensNode>() };
                var kids = Fs.Children(path);
                IEnumerable<LensNode> nodes;
                if (depth == 0)
                {
                    var bag = new ConcurrentBag<LensNode>();
                    Parallel.ForEach(kids, new ParallelOptions { MaxDegreeOfParallelism = 6 }, k =>
                    {
                        if (ct.IsCancellationRequested || k.IsReparse) return;
                        bag.Add(k.IsDir ? Build(k.Path, k.Name, depth + 1) : Leaf(k));
                    });
                    nodes = bag;
                }
                else
                {
                    var list = new List<LensNode>();
                    foreach (var k in kids)
                    {
                        if (ct.IsCancellationRequested) break;
                        if (k.IsReparse) continue;
                        list.Add(k.IsDir ? Build(k.Path, k.Name, depth + 1) : Leaf(k));
                    }
                    nodes = list;
                }
                LensNode Leaf(Entry k)
                {
                    var s = Interlocked.Add(ref seen, k.Size);
                    if (progress != null && (s & 0xFFFFFF) < k.Size) progress(s);
                    return new LensNode { Name = k.Name, Path = k.Path, Size = k.Size, IsDir = false, FileCount = 1 };
                }
                // keep memory in check: fold tiny files of deep folders into their parent
                long smallSize = 0; int smallCount = 0;
                foreach (var n in nodes)
                {
                    node.Size += n.Size; node.FileCount += n.FileCount;
                    if (n.IsDir || n.Size >= 1_000_000 || depth < 1) node.Children.Add(n);
                    else { smallSize += n.Size; smallCount++; }
                }
                if (smallCount > 0) node.Children.Add(new LensNode { Name = smallCount == 1 ? "1 small file" : $"{smallCount} small files", Path = null, Size = smallSize, FileCount = smallCount });
                node.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
                if (node.Children.Count > 400)
                {
                    var rest = node.Children.Skip(399).ToList();
                    node.Children = node.Children.Take(399).ToList();
                    node.Children.Add(new LensNode { Name = $"{rest.Count} smaller items", Path = null, Size = rest.Sum(r => r.Size), IsDir = false, FileCount = rest.Sum(r => r.FileCount) });
                }
                return node;
            }
            var name = System.IO.Path.GetFileName(root.TrimEnd('\\'));
            return Build(root, string.IsNullOrEmpty(name) ? root : name, 0);
        }
    }
}
