using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SuperPC.Core
{
    public sealed class Entry
    {
        public string Path;
        public string Name;
        public bool IsDir;
        public long Size;
        public DateTime Modified;
        public int Attributes;
        public bool IsReparse => (Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        /// <summary>Cloud placeholder (OneDrive "online-only"): reading it would download it.</summary>
        public bool IsCloudOnly => (Attributes & (Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_OFFLINE)) != 0;
    }

    /// <summary>File-system helpers. Two rules hold everywhere:
    /// 1) never follow a junction or symlink (a reparse point) while measuring or deleting — that's how cleaners end up
    ///    deleting things outside the folder they meant to clean;
    /// 2) user files go to the Recycle Bin; only known junk is deleted outright.</summary>
    public static class Fs
    {
        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public static string Windows => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        public static string ProgramFilesX86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        public static string Temp => Path.GetTempPath().TrimEnd('\\');
        public static string Downloads
        {
            get
            {
                try
                {
                    using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders");
                    var v = k?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                    if (!string.IsNullOrEmpty(v) && Directory.Exists(v)) return v;
                }
                catch { }
                return System.IO.Path.Combine(Home, "Downloads");
            }
        }

        public static string Combine(params string[] p) => System.IO.Path.Combine(p);

        public static string Norm(string p)
        {
            try { return System.IO.Path.GetFullPath(p).TrimEnd('\\').ToLowerInvariant(); } catch { return (p ?? "").TrimEnd('\\').ToLowerInvariant(); }
        }

        public static bool IsInside(string path, string root)
        {
            var a = Norm(path); var r = Norm(root);
            return a.Length > r.Length && a.StartsWith(r + "\\", StringComparison.Ordinal);
        }

        public static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

        /// <summary>Direct children of a folder (files and folders), without following anything.</summary>
        public static List<Entry> Children(string dir)
        {
            var list = new List<Entry>();
            if (string.IsNullOrEmpty(dir)) return list;
            var h = Native.FindFirstFileEx(LongPath(dir) + "\\*", Native.FindExInfoBasic, out var fd, Native.FindExSearchNameMatch, IntPtr.Zero, Native.FIND_FIRST_EX_LARGE_FETCH);
            if (h == Native.INVALID_HANDLE_VALUE) return list;
            try
            {
                do
                {
                    if (fd.cFileName == "." || fd.cFileName == "..") continue;
                    list.Add(ToEntry(dir, fd));
                } while (Native.FindNextFile(h, out fd));
            }
            finally { Native.FindClose(h); }
            return list;
        }

        static Entry ToEntry(string dir, Native.WIN32_FIND_DATA fd)
        {
            long ft = ((long)fd.ftLastWriteTime.dwHighDateTime << 32) | (uint)fd.ftLastWriteTime.dwLowDateTime;
            DateTime m; try { m = DateTime.FromFileTime(ft); } catch { m = DateTime.MinValue; }
            return new Entry
            {
                Path = System.IO.Path.Combine(dir, fd.cFileName), Name = fd.cFileName,
                IsDir = (fd.dwFileAttributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0,
                Size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow, Modified = m, Attributes = fd.dwFileAttributes,
            };
        }

        static string LongPath(string p) => p.Length >= 240 && !p.StartsWith(@"\\?\") ? @"\\?\" + p : p;

        /// <summary>Total size of a file or folder. Reparse points count as zero and are not entered.</summary>
        public static long Size(string path, CancellationToken ct = default)
        {
            try
            {
                var attr = File.GetAttributes(path);
                if ((attr & FileAttributes.ReparsePoint) != 0) return 0;
                if ((attr & FileAttributes.Directory) == 0) return new FileInfo(path).Length;
            }
            catch { return 0; }
            long total = 0;
            var stack = new Stack<string>(); stack.Push(path);
            while (stack.Count > 0)
            {
                if (ct.IsCancellationRequested) break;
                foreach (var e in Children(stack.Pop()))
                {
                    if (e.IsReparse) continue;
                    if (e.IsDir) stack.Push(e.Path); else total += e.Size;
                }
            }
            return total;
        }

        public static DateTime Modified(string p)
        {
            try { return Directory.Exists(p) ? Directory.GetLastWriteTime(p) : File.GetLastWriteTime(p); } catch { return DateTime.MinValue; }
        }

        /// <summary>Walks a tree and yields files; never enters reparse points, skips folders it can't read.</summary>
        public static IEnumerable<Entry> Walk(string root, Func<Entry, bool> enterDir = null, CancellationToken ct = default)
        {
            var stack = new Stack<string>(); stack.Push(root);
            while (stack.Count > 0)
            {
                if (ct.IsCancellationRequested) yield break;
                foreach (var e in Children(stack.Pop()))
                {
                    if (e.IsReparse) continue;
                    if (e.IsDir) { if (enterDir == null || enterDir(e)) stack.Push(e.Path); }
                    else yield return e;
                }
            }
        }

        /// <summary>Deletes a file or folder permanently, without following reparse points (a junction is removed, its target is left alone).
        /// Returns bytes that could not be removed (in use, no permission).</summary>
        public static long DeleteTree(string path)
        {
            try
            {
                var attr = File.GetAttributes(path);
                if ((attr & FileAttributes.ReparsePoint) != 0)
                {
                    if ((attr & FileAttributes.Directory) != 0) Directory.Delete(path, false); else File.Delete(path);
                    return 0;
                }
                if ((attr & FileAttributes.Directory) == 0)
                {
                    long s = 0; try { s = new FileInfo(path).Length; } catch { }
                    try { if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly); File.Delete(path); return 0; }
                    catch { return s; }
                }
            }
            catch (FileNotFoundException) { return 0; }
            catch (DirectoryNotFoundException) { return 0; }
            catch { return 0; }

            long left = 0;
            foreach (var e in Children(path))
            {
                if (e.IsReparse)
                {
                    try { if (e.IsDir) Directory.Delete(e.Path, false); else File.Delete(e.Path); } catch { }
                    continue;
                }
                left += DeleteTree(e.Path);
            }
            try { Directory.Delete(path, false); } catch { }
            return left;
        }

        /// <summary>Sends files/folders to the Recycle Bin. Returns the paths that could not be moved.</summary>
        public static List<string> Recycle(IEnumerable<string> paths)
        {
            var failed = new List<string>();
            foreach (var p in paths)
            {
                if (!Exists(p)) continue;
                var op = new Native.SHFILEOPSTRUCT
                {
                    wFunc = Native.FO_DELETE, pFrom = p + "\0\0",
                    fFlags = (ushort)(Native.FOF_ALLOWUNDO | Native.FOF_NOCONFIRMATION | Native.FOF_SILENT | Native.FOF_NOERRORUI | Native.FOF_WANTNUKEWARNING), // too big for the bin, or a drive without one: Windows asks instead of deleting for good
                };
                int r = Native.SHFileOperation(ref op);
                if (r != 0 || op.fAnyOperationsAborted || Exists(p)) failed.Add(p);
            }
            return failed;
        }

        public static (long size, long count) RecycleBinInfo()
        {
            var i = new Native.SHQUERYRBINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.SHQUERYRBINFO)) };
            try { if (Native.SHQueryRecycleBin(null, ref i) == 0) return (i.i64Size, i.i64NumItems); } catch { }
            return (0, 0);
        }

        public static bool EmptyRecycleBin()
        {
            try { return Native.SHEmptyRecycleBin(IntPtr.Zero, null, Native.SHERB_NOCONFIRMATION | Native.SHERB_NOPROGRESSUI | Native.SHERB_NOSOUND) == 0; }
            catch { return false; }
        }

        /// <summary>Overwrites a file with random data, renames and deletes it. On SSDs wear-levelling means old blocks may survive —
        /// the UI says so.</summary>
        public static bool Shred(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || (fi.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                if (fi.IsReadOnly) fi.IsReadOnly = false;
                long len = fi.Length;
                var buf = new byte[1 << 16];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None, buf.Length, FileOptions.WriteThrough))
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        fs.Position = 0; long w = 0;
                        while (w < len) { rng.GetBytes(buf); int n = (int)Math.Min(buf.Length, len - w); fs.Write(buf, 0, n); w += n; }
                        fs.Flush(true);
                    }
                    fs.SetLength(0);
                }
                var renamed = System.IO.Path.Combine(fi.DirectoryName, Guid.NewGuid().ToString("N"));
                File.Move(path, renamed);
                File.Delete(renamed);
                return true;
            }
            catch { return false; }
        }

        public static void Reveal(string path)
        {
            try
            {
                if (Directory.Exists(path)) System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
                else System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        public static void OpenUrl(string url)
        {
            if (!(url.StartsWith("https://") || url.StartsWith("mailto:") || url.StartsWith("ms-settings:") || url.StartsWith("windowsdefender:"))) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }

    public static class Fmt
    {
        public static string Bytes(long b)
        {
            if (b < 0) b = 0;
            string[] u = { "bytes", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1000 && i < u.Length - 1) { v /= 1000; i++; }
            if (i == 0) return b == 0 ? "0 KB" : $"{b} bytes";
            return (v >= 100 || i == 1 ? v.ToString("0") : v.ToString("0.#")) + " " + u[i];
        }

        public static string Ago(DateTime d)
        {
            if (d == DateTime.MinValue || d.Year < 1990) return "unknown";
            var s = DateTime.Now - d;
            if (s.TotalMinutes < 1) return "just now";
            if (s.TotalHours < 1) return $"{(int)s.TotalMinutes} min ago";
            if (s.TotalDays < 1) return $"{(int)s.TotalHours} hr ago";
            if (s.TotalDays < 7) return $"{(int)s.TotalDays} d ago";
            if (s.TotalDays < 30) return $"{(int)(s.TotalDays / 7)} wk ago";
            if (s.TotalDays < 365) return $"{(int)(s.TotalDays / 30)} mo ago";
            return $"{(int)(s.TotalDays / 365)} yr ago";
        }

        public static string Plural(int n, string one, string many = null) => $"{n} {(n == 1 ? one : (many ?? one + "s"))}";
    }
}
