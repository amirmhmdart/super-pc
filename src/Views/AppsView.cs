using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    public sealed class AppsView : ModuleView
    {
        public List<AppEntry> Desktop = new List<AppEntry>();
        public List<AppEntry> Store = new List<AppEntry>();
        public List<FileItem> EmptyDirs = new List<FileItem>();
        public List<UpdateEntry> Updates; string _updError; bool _updScanning;
        public bool HasScanned;
        string _tab = "all", _search = "", _current = "", _done = "";
        double _progress;
        List<AppEntry> _review; // apps whose leftovers are being reviewed
        readonly HashSet<string> _expanded = new HashSet<string>();

        public AppsView() : base(ModuleInfo.Applications)
        {
            AllowDrop = true;
            Drop += OnDrop;
        }

        public override string Badge => UpdateCount > 0 ? UpdateCount.ToString() : null;
        IEnumerable<AppEntry> All => Desktop.Concat(Store);
        public int UpdateCount => Updates?.Count ?? 0;

        public async Task ScanAsync(bool animated = true)
        {
            Go(Phase.Scanning);
            var start = DateTime.Now;
            Desktop = await Task.Run(() => { var l = AppScanner.ScanDesktop(); AppScanner.FillSizes(l); return l.OrderByDescending(a => a.Size).ToList(); });
            Store = await Task.Run(() => AppScanner.ScanStore());
            EmptyDirs = await Task.Run(() => AppScanner.EmptyFolders());
            if (animated) { var e = (DateTime.Now - start).TotalMilliseconds; if (e < 1200) await Task.Delay(1200 - (int)e); }
            HasScanned = true; _review = null;
            Go(Phase.Results);
            if (Updates == null) _ = ScanUpdatesAsync();
        }

        public async Task ScanUpdatesAsync()
        {
            if (_updScanning) return;
            _updScanning = true; Render();
            string err = null;
            var u = await Task.Run(() => AppScanner.ScanUpdates(out err));
            Updates = u; _updError = err; _updScanning = false;
            Render(); if (Main?.Smart.Phase == Phase.Results) Main.Smart.Render();
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] files) || files.Length == 0) return;
            if (!HasScanned) return;
            var app = AppScanner.Match(files[0], Desktop);
            if (app == null) { Main.Info("Not found", "Super PC couldn't match that file to an installed app."); return; }
            foreach (var a in All) a.Selected = a == app;
            _tab = "all"; _search = app.Name; Render();
            AskUninstall();
        }

        IEnumerable<AppEntry> Filtered()
        {
            IEnumerable<AppEntry> src = _tab switch
            {
                "large" => Desktop.Concat(Store).Where(a => a.Size >= 500_000_000).OrderByDescending(a => a.Size),
                "store" => Store,
                _ => Desktop,
            };
            if (!string.IsNullOrWhiteSpace(_search)) src = src.Where(a => a.Name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0 || a.Publisher.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0);
            return src;
        }

        void AskUninstall()
        {
            var sel = All.Where(a => a.Selected).ToList();
            if (sel.Count == 0) return;
            var names = string.Join(", ", sel.Take(4).Select(a => a.Name)) + (sel.Count > 4 ? $" and {sel.Count - 4} more" : "");
            Main.Confirm(sel.Count == 1 ? $"Uninstall {sel[0].Name}?" : $"Uninstall {sel.Count} apps?",
                $"{names}. Each app's own uninstaller runs first; then Super PC shows you the leftovers it found before removing anything." +
                (Prefs.Shared.RestorePointFirst && sel.Any(a => !a.IsStore) ? " A restore point is created first." : ""),
                "Uninstall", Info.Colors, () => _ = UninstallAsync(sel), danger: true);
        }

        async Task UninstallAsync(List<AppEntry> sel)
        {
            Go(Phase.Working);
            if (Prefs.Shared.RestorePointFirst && sel.Any(a => !a.IsStore))
            {
                _current = "Creating a restore point…"; _progress = 0.02; Render();
                await Elevated.RunAsync("maint", "restore");
            }
            var others = Desktop.Concat(Store).Except(sel).ToList();
            int i = 0;
            foreach (var a in sel)
            {
                _current = $"Uninstalling {a.Name}… follow the app's uninstaller if it opens."; _progress = (double)i++ / sel.Count; Render();
                await AppScanner.RunUninstaller(a);
                _current = $"Looking for {a.Name} leftovers…"; Render();
                a.Leftovers = await Task.Run(() => AppScanner.FindLeftovers(a, others));
            }
            _progress = 1;
            var gone = sel.Where(a => !AppScanner.StillInstalled(a) || a.IsStore).ToList();
            _review = sel.Where(a => a.Leftovers.Count > 0 || AppScanner.StillInstalled(a)).ToList();
            Prefs.Shared.Log("Uninstalled apps", 0);
            if (_review.Count == 0) { _done = $"{Fmt.Plural(gone.Count, "app")} removed. No leftovers found."; await RefreshLists(); Go(Phase.Done); }
            else Go(Phase.Results);
        }

        async Task RemoveLeftoversAsync()
        {
            var items = _review.SelectMany(a => a.Leftovers).Where(f => f.Selected).ToList();
            long size = items.Sum(f => f.Size);
            Go(Phase.Working); _current = "Removing leftovers…"; _progress = 0.5; Render();
            var (removed, failed) = await AppScanner.RemoveLeftovers(items);
            Prefs.Shared.Log("App leftovers", size);
            _done = $"Removed {Fmt.Plural(removed, "leftover")} ({Fmt.Bytes(size)})." + (failed > 0 ? $" {failed} couldn't be removed." : "") + " Files are in the Recycle Bin; registry keys were backed up.";
            _review = null;
            await RefreshLists();
            Go(Phase.Done);
        }

        async Task RefreshLists()
        {
            Desktop = await Task.Run(() => { var l = AppScanner.ScanDesktop(); AppScanner.FillSizes(l); return l; });
            Store = await Task.Run(() => AppScanner.ScanStore());
        }

        async Task UpdateSelectedAsync()
        {
            var sel = Updates.Where(u => u.Selected).ToList();
            Go(Phase.Working);
            int ok = 0, i = 0;
            foreach (var u in sel)
            {
                _current = $"Updating {u.Name} to {u.Available}…"; _progress = (double)i++ / sel.Count; Render();
                if (await AppScanner.Update(u)) ok++;
            }
            _progress = 1;
            Prefs.Shared.Log("App updates", 0);
            _done = $"{ok} of {Fmt.Plural(sel.Count, "app")} updated." + (ok < sel.Count ? " Some apps need to be closed first, or update themselves." : "");
            Updates = null;
            Go(Phase.Done);
            _ = ScanUpdatesAsync();
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle: return Screens.Landing(Info, "Scan", () => _ = ScanAsync(), T("Tip: drag an app or its shortcut here to uninstall it.", 13, opacity: 0.5));
                case Phase.Scanning: return Screens.Scanning(Info, "Finding your apps…", "Desktop apps, Microsoft Store apps and leftovers");
                case Phase.Working: return Screens.Working(Info, "Working…", _progress, _current);
                case Phase.Done: return Screens.Done(Info, "Done", _done, () => Go(Phase.Results));
            }
            if (_review != null) return Review();

            var tabs = Cols("auto", "*", "260");
            var tabRow = H(0,
                Tab($"All apps  {Desktop.Count}", _tab == "all", () => { _tab = "all"; Render(); }, Info.Colors, "apps"),
                Tab($"Large  {All.Count(a => a.Size >= 500_000_000)}", _tab == "large", () => { _tab = "large"; Render(); }, Info.Colors, "apps"),
                Tab($"Store apps  {Store.Count}", _tab == "store", () => { _tab = "store"; Render(); }, Info.Colors, "apps"),
                Tab(_updScanning ? "Updates  …" : $"Updates  {UpdateCount}", _tab == "updates", () => { _tab = "updates"; Render(); }, Info.Colors, "apps"),
                Tab($"Leftovers  {EmptyDirs.Count}", _tab == "left", () => { _tab = "left"; Render(); }, Info.Colors, "apps"));
            tabs.Add(tabRow.Col(0));
            if (_tab != "updates" && _tab != "left")
            {
                var sb = SearchBox("Search apps", s => { _search = s; RenderList(); }, _search);
                tabs.Add(sb.Col(2));
            }
            if (_tab == "updates") return UpdatesView(tabs);
            if (_tab == "left") return LeftoversView(tabs);

            _listHost = new ContentControl { Focusable = false, Content = ListBody() };
            var count = All.Count(a => a.Selected);
            var un = Primary(count == 0 ? "Uninstall" : $"Uninstall {count}", Info.Colors, AskUninstall);
            un.IsEnabled = count > 0;
            _un = un;
            return Screens.Results(Info, $"{Fmt.Plural(Desktop.Count + Store.Count, "app")} installed", "Uninstall removes the app plus its files, settings and registry keys. Drag an app here to find it.", _listHost, Screens.Rescan(() => _ = ScanAsync()), un, tabs);
        }

        ContentControl _listHost; Button _un;
        void UpdateUninstallButton()
        {
            if (_un == null) return;
            var n = All.Count(a => a.Selected);
            _un.Content = T(n == 0 ? "Uninstall" : $"Uninstall {n}", 14.5, FontWeights.SemiBold);
            _un.IsEnabled = n > 0;
        }
        void RenderList() { if (_listHost != null) _listHost.Content = ListBody(); }

        UIElement ListBody()
        {
            var list = new VirtualList();
            foreach (var a in Filtered())
            {
                var sub = string.Join(" · ", new[] { a.Publisher, a.Installed > DateTime.MinValue ? "installed " + Fmt.Ago(a.Installed) : null }.Where(s => !string.IsNullOrEmpty(s)));
                var iconSrc = a.Icon; string fallback = a.InstallLocation;
                list.Add(() =>
                {
                    var c = Check(a.Selected, on => { a.Selected = on; UpdateUninstallButton(); }, Info.Colors);
                    AutomationName(c, a.Name);
                    var icon = new Image { Width = 34, Height = 34 };
                    var row = Screens.Row(c, icon, a.Name, sub, a.Size > 0 ? a.Size : (long?)null, null, string.IsNullOrEmpty(a.Version) ? null : T(a.Version, 12, opacity: 0.45).VCenter());
                    Task.Run(() => Icons_.For(string.IsNullOrEmpty(iconSrc) ? null : iconSrc) ?? (Directory.Exists(fallback) ? Icons_.For(fallback) : null))
                        .ContinueWith(t => icon.Dispatcher.BeginInvoke(new Action(() => icon.Source = t.Result ?? Icons_.For("x.exe"))));
                    return row;
                });
            }
            if (list.Count == 0) return Screens.Empty("", "No apps match", "Try a different search.");
            return list.Build();
        }

        UIElement Review()
        {
            var list = new StackPanel();
            foreach (var a in _review)
            {
                var still = AppScanner.StillInstalled(a);
                list.Children.Add(T(a.Name, 17, FontWeights.Bold).M(4, list.Children.Count == 0 ? 0 : 14, 0, 6));
                if (still) list.Children.Add(Screens.Notice("", "The uninstaller didn't finish or was cancelled — the app is still installed. Its leftovers are only shown so you can decide.", Amber).M(0, 0, 0, 8));
                foreach (var f in a.Leftovers)
                {
                    var c = Check(f.Selected && !still, on => { f.Selected = on; Render(); }, Info.Colors);
                    if (still) f.Selected = false;
                    AutomationName(c, f.Path);
                    bool reg = AppScanner.IsRegistryItem(f);
                    list.Children.Add(Screens.Row(c, reg ? (UIElement)Tile("", new[] { Sky, Violet }, 32) : FileIcon(f.Path, 30), reg ? f.Path : f.Name, reg ? f.Note : f.Note + " · " + f.Path, reg ? (long?)null : f.Size,
                        reg ? null : IconButton("", () => Fs.Reveal(f.Path), "Show in Explorer", 30)));
                }
            }
            var sel = _review.SelectMany(a => a.Leftovers).Where(f => f.Selected).ToList();
            var go = Primary(sel.Count == 0 ? "Remove" : $"Remove {sel.Count}  ·  {Fmt.Bytes(sel.Sum(f => f.Size))}", Info.Colors, () => _ = RemoveLeftoversAsync());
            go.IsEnabled = sel.Count > 0;
            return Screens.Results(Info, "Leftovers found", "Files go to the Recycle Bin; registry keys are saved to a .reg backup before they're removed.", Scroll(list),
                Ghost("Skip", async () => { _review = null; await RefreshLists(); Render(); }), go);
        }

        UIElement UpdatesView(UIElement tabs)
        {
            UIElement body;
            if (_updScanning || Updates == null)
                body = V(16, Spinner(Info.Colors, 90).Center(), T("Checking for updates with winget…", 14, opacity: 0.6).Center()).Let(v => { v.VerticalAlignment = VerticalAlignment.Center; return (UIElement)v; });
            else if (_updError != null) body = Screens.Empty("", "Can't check for updates", _updError);
            else if (Updates.Count == 0) body = Screens.Empty("", "Everything's up to date", "All apps winget knows about are on the latest version.");
            else
            {
                var list = new StackPanel();
                foreach (var u in Updates)
                {
                    var c = Check(u.Selected, on => { u.Selected = on; Render(); }, Info.Colors);
                    AutomationName(c, u.Name);
                    var skip = Ghost("Skip", () => { Prefs.Shared.SkippedUpdates.Add(u.Id); Prefs.Shared.Save(); Updates.Remove(u); Render(); }, null, 12.5).Tip("Don't offer this update again");
                    list.Children.Add(Screens.Row(c, Tile("", new[] { Mint, Aqua }, 34), u.Name, $"{u.Version}  →  {u.Available}   ·   {u.Id}", null, skip));
                }
                body = Scroll(list);
            }
            var n = Updates?.Count(u => u.Selected) ?? 0;
            var upd = Primary(n == 0 ? "Update" : $"Update {n}", Info.Colors, () => _ = UpdateSelectedAsync());
            upd.IsEnabled = n > 0 && !_updScanning;
            return Screens.Results(Info, Updates == null ? "Checking for updates" : $"{Fmt.Plural(Updates.Count, "update")} available", "Updates come from the official Windows Package Manager (winget) sources and install silently.",
                body, Ghost("Check again", () => _ = ScanUpdatesAsync(), ""), upd, tabs);
        }

        UIElement LeftoversView(UIElement tabs)
        {
            var list = new StackPanel();
            list.Children.Add(Screens.Notice("", "Empty folders left behind in AppData, ProgramData and Program Files by apps you already removed. Removing them is always safe.", Sky).M(0, 0, 0, 10));
            foreach (var f in EmptyDirs)
            {
                var c = Check(f.Selected, on => { f.Selected = on; Render(); }, Info.Colors);
                AutomationName(c, f.Path);
                list.Children.Add(Screens.Row(c, FileIcon(f.Path, 30), f.Name, f.Path, null, H(6, IconButton("", () => Fs.Reveal(f.Path), "Show in Explorer", 30), Screens.Protect(f.Path, () => { EmptyDirs.Remove(f); Render(); }))));
            }
            if (EmptyDirs.Count == 0) list.Children.Add(Screens.Empty("", "No leftovers", "No empty app folders found."));
            var sel = EmptyDirs.Where(f => f.Selected).ToList();
            var go = Primary(sel.Count == 0 ? "Remove" : $"Remove {sel.Count}", Info.Colors, async () =>
            {
                Go(Phase.Working); _current = "Removing empty folders…"; _progress = 0.5; Render();
                var (removed, failed) = await AppScanner.RemoveLeftovers(sel);
                _done = $"Removed {Fmt.Plural(removed, "empty folder")}." + (failed > 0 ? $" {failed} couldn't be removed." : "");
                EmptyDirs = await Task.Run(() => AppScanner.EmptyFolders());
                Go(Phase.Done);
            });
            go.IsEnabled = sel.Count > 0;
            return Screens.Results(Info, $"{Fmt.Plural(EmptyDirs.Count, "leftover folder")}", "From apps that are already gone.", Scroll(list), Screens.Rescan(() => _ = ScanAsync()), go, tabs);
        }
    }

    /// <summary>A lazily realised list: rows are created as they scroll into view (hundreds of apps stay smooth).</summary>
    public sealed class VirtualList
    {
        readonly List<Func<UIElement>> _rows = new List<Func<UIElement>>();
        public int Count => _rows.Count;
        public void Add(Func<UIElement> f) => _rows.Add(f);
        public UIElement Build()
        {
            var lb = new ItemsControl { Focusable = false };
            lb.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingPanel.SetIsVirtualizing(lb, true);
            VirtualizingPanel.SetVirtualizationMode(lb, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(lb, true);
            var tpl = new ControlTemplate(typeof(ItemsControl));
            var sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.SetValue(ScrollViewer.FocusableProperty, false);
            sv.SetValue(ScrollViewer.CanContentScrollProperty, true);
            sv.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            tpl.VisualTree = sv;
            lb.Template = tpl;
            var dt = new DataTemplate();
            var cc = new FrameworkElementFactory(typeof(LazyRow));
            cc.SetBinding(LazyRow.FactoryProperty, new System.Windows.Data.Binding());
            dt.VisualTree = cc;
            lb.ItemTemplate = dt;
            lb.ItemsSource = _rows;
            return lb;
        }
    }

    public sealed class LazyRow : ContentControl
    {
        public static readonly DependencyProperty FactoryProperty = DependencyProperty.Register("Factory", typeof(Func<UIElement>), typeof(LazyRow),
            new PropertyMetadata(null, (d, e) => ((LazyRow)d).Content = (e.NewValue as Func<UIElement>)?.Invoke()));
        public Func<UIElement> Factory { get => (Func<UIElement>)GetValue(FactoryProperty); set => SetValue(FactoryProperty, value); }
        public LazyRow() { Focusable = false; }
    }
}
