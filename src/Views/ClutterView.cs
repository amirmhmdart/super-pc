using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    public sealed class ClutterView : ModuleView
    {
        public List<FileItem> Large = new List<FileItem>(), Installers = new List<FileItem>(), Empty = new List<FileItem>();
        public List<DupGroup> Dups = new List<DupGroup>();
        public bool HasScanned, FullScan;
        string _tab = "large", _status = "", _done = "", _current = "";
        double _progress; string _report;
        CancellationTokenSource _cts;

        public ClutterView() : base(ModuleInfo.Clutter) { }

        public long LargeTotal => Large.Sum(f => f.Size);
        public long Found => LargeTotal + Installers.Sum(f => f.Size) + Dups.Sum(d => d.Wasted);

        IEnumerable<FileItem> Selected => _tab switch
        {
            "dups" => Dups.SelectMany(d => d.Items.Where(i => i.Selected)),
            "inst" => Installers.Where(i => i.Selected),
            "empty" => Empty.Where(i => i.Selected),
            _ => Large.Where(i => i.Selected),
        };

        /// <summary>full=false is Smart Care's quick pass (large files and installers only, no hashing).</summary>
        public async Task ScanAsync(bool animated = true, bool full = true)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource(); var ct = _cts.Token;
            Go(Phase.Scanning);
            var start = DateTime.Now;
            try
            {
                _status = "Large and old files"; Render();
                Large = await Task.Run(() => ClutterScanner.Large(ct));
                _status = "Old installers in Downloads"; Render();
                Installers = await Task.Run(() => ClutterScanner.Installers());
                if (full)
                {
                    _status = "Duplicates"; Render();
                    Dups = await Task.Run(() => ClutterScanner.Duplicates(ct, s => Dispatcher.BeginInvoke(new Action(() => { _status = s; Render(); }))));
                    _status = "Empty folders"; Render();
                    Empty = await Task.Run(() => ClutterScanner.EmptyFolders(ct));
                }
            }
            catch (OperationCanceledException) { }
            if (animated) { var e = (DateTime.Now - start).TotalMilliseconds; if (e < 900) await Task.Delay(900 - (int)e); }
            HasScanned = true; FullScan = full;
            Go(Phase.Results);
        }

        async Task RemoveAsync(bool shred)
        {
            var items = Selected.ToList();
            long size = items.Sum(i => i.Size);
            Go(Phase.Working);
            int done = 0, failed = 0; var report = new Report();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                _current = it.Path; _progress = (double)i / items.Count;
                if (i % 3 == 0) Render();
                bool ok = shred ? await Task.Run(() => Fs.Shred(it.Path)) : (await Task.Run(() => Fs.Recycle(new[] { it.Path }))).Count == 0;
                if (ok) done++; else failed++;
                report.Add(it.Path, it.Size, !ok ? "kept" : shred ? "shredded" : "to bin");
            }
            _progress = 1;
            Prefs.Shared.Log(shred ? "Shredded files" : "Clutter to Recycle Bin", size, _report = report.Save(shred ? "Shredded files" : "Clutter to Recycle Bin"));
            _done = (shred ? $"Shredded {Fmt.Plural(done, "file")}." : $"Moved {Fmt.Plural(done, "item")} ({Fmt.Bytes(size)}) to the Recycle Bin.") + (failed > 0 ? $" {failed} couldn't be removed (in use?)." : "");
            var gone = new HashSet<string>(items.Where(i => !Fs.Exists(i.Path)).Select(i => i.Path));
            Large.RemoveAll(i => gone.Contains(i.Path)); Installers.RemoveAll(i => gone.Contains(i.Path)); Empty.RemoveAll(i => gone.Contains(i.Path));
            foreach (var d in Dups) d.Items.RemoveAll(i => gone.Contains(i.Path));
            Dups.RemoveAll(d => d.Items.Count < 2);
            Go(Phase.Done);
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle: return Screens.Landing(Info, "Scan", () => _ = ScanAsync());
                case Phase.Scanning: return Screens.Scanning(Info, "Looking through your files…", _status, null, () => _cts?.Cancel());
                case Phase.Working: return Screens.Working(Info, "Tidying up…", _progress, _current);
                case Phase.Done: return Screens.Done(Info, "Done", _done, () => Go(Phase.Results), Screens.ReportButton(_report)?.Center());
            }
            var tabs = H(0,
                Tab($"Large & old  {Large.Count}", _tab == "large", () => { _tab = "large"; Render(); }, Info.Colors, "clutter"),
                Tab(FullScan ? $"Duplicates  {Dups.Count}" : "Duplicates", _tab == "dups", () => { _tab = "dups"; Render(); }, Info.Colors, "clutter"),
                Tab($"Old installers  {Installers.Count}", _tab == "inst", () => { _tab = "inst"; Render(); }, Info.Colors, "clutter"),
                Tab(FullScan ? $"Empty folders  {Empty.Count}" : "Empty folders", _tab == "empty", () => { _tab = "empty"; Render(); }, Info.Colors, "clutter"));

            UIElement body;
            if (!FullScan && (_tab == "dups" || _tab == "empty"))
                body = V(14, Screens.Empty("", "Not checked yet", "Smart Care did a quick pass. Run a full scan to find duplicates and empty folders."), Primary("Full scan", Info.Colors, () => _ = ScanAsync()).Center());
            else
            {
                var list = new VirtualList();
                if (_tab == "dups")
                {
                    foreach (var d in Dups)
                    {
                        var grp = d;
                        list.Add(() => T($"{Fmt.Plural(grp.Items.Count, "copy", "copies")} · {Fmt.Bytes(grp.Size)} each · {Fmt.Bytes(grp.Wasted)} wasted", 13, FontWeights.SemiBold, 0.7).M(6, 10, 0, 6));
                        foreach (var it in d.Items) { var f = it; list.Add(() => FileRow(f)); }
                    }
                }
                else foreach (var it in (_tab == "inst" ? Installers : _tab == "empty" ? Empty : Large)) { var f = it; list.Add(() => FileRow(f)); }
                body = list.Count == 0 ? Screens.Empty("", "Nothing here", _tab == "large" ? $"No files over {Prefs.Shared.LargeFileMB} MB in your folders." : "All tidy.") : list.Build();
            }
            var sel = Selected.ToList();
            var right = H(10);
            if (_tab == "large" || _tab == "dups")
            {
                var shred = Ghost("Shred", () => Main.Confirm("Shred selected files?", "Shredding overwrites the files with random data before deleting them — they can't be recovered and don't go to the Recycle Bin. On SSDs, Windows' TRIM normally handles this; shredding is most useful on hard drives and USB sticks.", "Shred", Info.Colors, () => _ = RemoveAsync(true), danger: true), "");
                right.Children.Add(shred);
            }
            var rem = Primary(sel.Count == 0 ? "Remove" : $"Remove {sel.Count}  ·  {Fmt.Bytes(sel.Sum(i => i.Size))}", Info.Colors, () => { var s = Selected.ToList(); Main.Review($"Move {Fmt.Plural(s.Count, "item")} to the Recycle Bin?",
                s.Take(100).Select(i => new PlanItem { Glyph = "\uE74D", Title = i.Name, Detail = System.IO.Path.GetDirectoryName(i.Path), Risk = _tab == "empty" || _tab == "inst" ? Risk.Safe : Risk.Care, Size = i.Size }).ToList(), "Move", Info.Colors, () => _ = RemoveAsync(false),
                "You can put them back from the Recycle Bin. If something is too big for the bin, Windows asks you before deleting it for good." + (s.Count > 100 ? $" The first 100 of {s.Count} are listed." : "")); });
            rem.IsEnabled = sel.Count > 0;
            _rem = rem;
            right.Children.Add(rem.M(10, 0, 0, 0));
            var subtitle = _tab switch
            {
                "dups" => "Identical files (checked byte for byte). The oldest copy in each group is kept unticked.",
                "inst" => $"Installers in Downloads older than {Prefs.Shared.InstallerAgeDays} days. You can download them again any time.",
                "empty" => "Folders in your user folders with nothing inside.",
                _ => "Your biggest files. Nothing is ticked: pick what you no longer need. Removed items go to the Recycle Bin.",
            };
            return Screens.Results(Info, Fmt.Bytes(Found) + " to review", subtitle, body, Screens.Rescan(() => _ = ScanAsync()), right, tabs);
        }

        Button _rem;
        void UpdateBar()
        {
            if (_rem == null) return;
            var sel = Selected.ToList();
            _rem.Content = T(sel.Count == 0 ? "Remove" : $"Remove {sel.Count}  ·  {Fmt.Bytes(sel.Sum(i => i.Size))}", 14.5, FontWeights.SemiBold);
            _rem.IsEnabled = sel.Count > 0;
        }

        UIElement FileRow(FileItem f)
        {
            var c = Check(f.Selected, on => { f.Selected = on; UpdateBar(); }, Info.Colors);
            AutomationName(c, f.Name);
            var sub = (string.IsNullOrEmpty(f.Note) ? "" : f.Note + " · ") + (f.Modified > DateTime.MinValue ? "modified " + Fmt.Ago(f.Modified) + " · " : "") + System.IO.Path.GetDirectoryName(f.Path);
            return Screens.Row(c, FileIcon(f.Path, 30), f.Name, sub, f.Size > 0 ? f.Size : (long?)null, H(6, IconButton("", () => Fs.Reveal(f.Path), "Show in Explorer", 30), Screens.Protect(f.Path, () => { Large.Remove(f); Installers.Remove(f); Empty.Remove(f); foreach (var d in Dups) d.Items.Remove(f); Dups.RemoveAll(d => d.Items.Count < 2); Render(); })));
        }
    }
}
