using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    public sealed class LensView : ModuleView
    {
        LensNode _root; readonly List<LensNode> _path = new List<LensNode>();
        long _seen; CancellationTokenSource _cts; string _scanningPath = "";

        public LensView() : base(ModuleInfo.SpaceLens) { }

        static readonly string[][] Palette =
        {
            new[] { Aqua, Sky }, new[] { Violet, Magenta }, new[] { Pink, Rose }, new[] { Amber, Coral }, new[] { Mint, Teal },
            new[] { Lilac, Violet }, new[] { Sky, Violet }, new[] { Peach, Amber }, new[] { Teal, Aqua }, new[] { Magenta, Pink },
        };

        public void ShowMap(LensNode node) { _root = node; _path.Clear(); _path.Add(node); Go(Phase.Results); }

        async void Scan(string root)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource(); var ct = _cts.Token;
            _scanningPath = root; _seen = 0;
            Go(Phase.Scanning);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (s, e) => Render();
            timer.Start();
            var node = await Task.Run(() => Lens.Scan(root, ct, b => Interlocked.Exchange(ref _seen, b)));
            timer.Stop();
            if (ct.IsCancellationRequested) { Go(Phase.Idle); return; }
            _root = node; _path.Clear(); _path.Add(node);
            Go(Phase.Results);
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle:
                    {
                        var drives = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                        foreach (var d in DriveInfo.GetDrives().Where(d => { try { return d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable); } catch { return false; } }))
                        {
                            double used = 1 - (double)d.AvailableFreeSpace / d.TotalSize;
                            var label = string.IsNullOrEmpty(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB drive" : "Local Disk") : d.VolumeLabel;
                            var card = Glass(V(8, H(10, Glyph("", 20, Grad(Info.Colors)), V(0, T($"{label} ({d.Name.TrimEnd('\\')})", 14, FontWeights.SemiBold), T($"{Fmt.Bytes(d.AvailableFreeSpace)} free of {Fmt.Bytes(d.TotalSize)}", 12, opacity: 0.6))), Bar(used, Info.Colors, 5)), 22, 14);
                            card.Width = 250;
                            var root = d.RootDirectory.FullName;
                            drives.Children.Add(Plain(card, () => Scan(root), 16).M(6));
                        }
                        var extra = V(10, drives, H(10, Ghost("Your user folder", () => Scan(Fs.Home), ""), Ghost("Choose a folder…", PickFolder, "")).Center());
                        return Screens.Landing(Info, "Scan", () => Scan(Sys.SystemDrive), extra);
                    }
                case Phase.Scanning:
                    return Screens.Scanning(Info, Fmt.Bytes(Interlocked.Read(ref _seen)) + " mapped", _scanningPath, null, () => _cts?.Cancel());
            }
            var cur = _path.Last();
            var crumbs = new WrapPanel();
            for (int i = 0; i < _path.Count; i++)
            {
                int idx = i;
                if (i > 0) crumbs.Children.Add(Glyph("", 10, W(0.4)).M(6, 0, 6, 0));
                crumbs.Children.Add(Plain(T(_path[i].Name, 13.5, i == _path.Count - 1 ? FontWeights.Bold : FontWeights.Medium, i == _path.Count - 1 ? 1 : 0.65).M(6, 4, 6, 4), () => { _path.RemoveRange(idx + 1, _path.Count - idx - 1); Render(); }, 8));
            }
            var map = new Treemap(cur, Palette, n => { if (n.IsDir && n.Children?.Count > 0) { _path.Add(n); Render(); } }, Menu);
            var body = Glass(map, 26, 8);
            var left = H(10, _path.Count > 1 ? Screens.Back(() => { _path.RemoveAt(_path.Count - 1); Render(); }) : null, Ghost("New scan", () => Go(Phase.Idle), ""));
            var right = Ghost("Show in Explorer", () => Fs.Reveal(cur.Path), "");
            return Screens.Results(Info, Fmt.Bytes(cur.Size), $"{cur.Name} · {cur.FileCount:N0} files. Click a folder to go inside; right-click for more.", body, left, right, crumbs);
        }

        void PickFolder()
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = L.Plain("Choose a folder to map"), ShowNewFolderButton = false };
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) Scan(dlg.SelectedPath);
        }

        ContextMenu Menu(LensNode n)
        {
            if (n.Path == null) return null;
            var m = new ContextMenu();
            MenuItem Item(string h, Action a) { var i = new MenuItem { Header = L.Plain(h) }; i.Click += (s, e) => a(); return i; }
            if (n.IsDir) m.Items.Add(Item("Open", () => { _path.Add(n); Render(); }));
            m.Items.Add(Item("Show in Explorer", () => Fs.Reveal(n.Path)));
            m.Items.Add(Item("Move to Recycle Bin…", () => Main.Confirm($"Move \"{n.Name}\" to the Recycle Bin?", $"{Fmt.Bytes(n.Size)}. You can put it back from the Recycle Bin.", "Move", Info.Colors, async () =>
            {
                var failed = await Task.Run(() => Fs.Recycle(new[] { n.Path }));
                if (failed.Count > 0) { Main.Info("Couldn't move it", "It may be in use, or need admin rights."); return; }
                Prefs.Shared.Log("Space Lens", n.Size);
                var parent = _path.Last();
                parent.Children.Remove(n);
                foreach (var p in _path) p.Size -= n.Size;
                Render();
            }, danger: true)));
            return m;
        }
    }

    /// <summary>Squarified treemap (Bruls, Huizing & van Wijk) drawn with lightweight tiles.</summary>
    public sealed class Treemap : Canvas
    {
        readonly LensNode _node; readonly string[][] _pal; readonly Action<LensNode> _open; readonly Func<LensNode, ContextMenu> _menu;

        public Treemap(LensNode node, string[][] pal, Action<LensNode> open, Func<LensNode, ContextMenu> menu)
        {
            _node = node; _pal = pal; _open = open; _menu = menu; ClipToBounds = true;
            SizeChanged += (s, e) => Layout();
        }

        void Layout()
        {
            Children.Clear();
            var items = (_node.Children ?? new List<LensNode>()).Where(c => c.Size > 0).OrderByDescending(c => c.Size).Take(160).ToList();
            if (items.Count == 0 || ActualWidth < 10 || ActualHeight < 10) return;
            double total = items.Sum(i => (double)i.Size), area = ActualWidth * ActualHeight;
            var rects = new List<(LensNode n, Rect r)>();
            Squarify(items.Select(i => (i, i.Size / total * area)).ToList(), new Rect(0, 0, ActualWidth, ActualHeight), rects);
            int k = 0;
            foreach (var (n, r) in rects)
            {
                if (r.Width < 2 || r.Height < 2) continue;
                var pal = n.Path == null ? new[] { "#4B5563", "#374151" } : _pal[k++ % _pal.Length];
                var tile = new Border
                {
                    Width = Math.Max(0, r.Width - 3), Height = Math.Max(0, r.Height - 3), CornerRadius = new CornerRadius(Math.Min(12, Math.Min(r.Width, r.Height) / 5)),
                    Background = K.Grad(pal, n.IsDir ? 0.78 : 0.5), BorderBrush = K.W(0.22), BorderThickness = new Thickness(1), Cursor = n.IsDir ? System.Windows.Input.Cursors.Hand : null,
                    ToolTip = L.Tr($"{n.Name}\n{Fmt.Bytes(n.Size)}" + (n.IsDir ? $" · {n.FileCount:N0} files" : "")),
                };
                if (r.Width > 70 && r.Height > 38)
                {
                    var v = new StackPanel { Margin = new Thickness(10, 8, 8, 6) };
                    v.Children.Add(K.H(6, n.IsDir ? K.Glyph("", 12) : null, K.T("\u200E" + n.Name, 13, FontWeights.SemiBold)));
                    if (r.Height > 56) v.Children.Add(K.T(Fmt.Bytes(n.Size), 12, opacity: 0.8));
                    tile.Child = v;
                }
                tile.MouseLeftButtonUp += (s, e) => _open(n);
                tile.ContextMenuOpening += (s, e) => { var m = _menu(n); if (m == null) e.Handled = true; else tile.ContextMenu = m; };
                tile.ContextMenu = new ContextMenu();
                tile.MouseEnter += (s, e) => tile.BorderBrush = K.W(0.7);
                tile.MouseLeave += (s, e) => tile.BorderBrush = K.W(0.22);
                SetLeft(tile, r.X + 1.5); SetTop(tile, r.Y + 1.5);
                Children.Add(tile);
            }
        }

        static void Squarify(List<(LensNode n, double a)> items, Rect rect, List<(LensNode, Rect)> outp)
        {
            int i = 0;
            while (i < items.Count)
            {
                double side = Math.Min(rect.Width, rect.Height);
                if (side <= 0) return;
                var row = new List<(LensNode n, double a)> { items[i] };
                double worst = Worst(row, side);
                int j = i + 1;
                while (j < items.Count)
                {
                    row.Add(items[j]);
                    double w = Worst(row, side);
                    if (w > worst) { row.RemoveAt(row.Count - 1); break; }
                    worst = w; j++;
                }
                double sum = row.Sum(x => x.a);
                if (rect.Width >= rect.Height)
                {
                    double w = sum / rect.Height, y = rect.Y;
                    foreach (var (n, a) in row) { double h = a / w; outp.Add((n, new Rect(rect.X, y, w, h))); y += h; }
                    rect = new Rect(rect.X + w, rect.Y, Math.Max(0, rect.Width - w), rect.Height);
                }
                else
                {
                    double h = sum / rect.Width, x = rect.X;
                    foreach (var (n, a) in row) { double w = a / h; outp.Add((n, new Rect(x, rect.Y, w, h))); x += w; }
                    rect = new Rect(rect.X, rect.Y + h, rect.Width, Math.Max(0, rect.Height - h));
                }
                i = j;
            }
        }

        static double Worst(List<(LensNode n, double a)> row, double side)
        {
            double s = row.Sum(x => x.a), max = row.Max(x => x.a), min = row.Min(x => x.a);
            double s2 = s * s, w2 = side * side;
            return Math.Max(w2 * max / s2, s2 / (w2 * min));
        }
    }
}
