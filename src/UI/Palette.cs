using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SuperPC.Core;
using SuperPC.Models;
using static SuperPC.UI.K;

namespace SuperPC.UI
{
    /// <summary>Ctrl+K: type, press Enter. Every action without leaving the keyboard.</summary>
    public static class Palette
    {
        sealed class Cmd { public string Title, Sub, Glyph, Keys; public Action Run; }

        static List<Cmd> Commands(MainWindow w) => new List<Cmd>
        {
            new Cmd { Title = "Smart Care", Sub = "Scan everything", Glyph = "", Keys = "Ctrl+1", Run = () => { w.Show(w.Smart); _ = w.Smart.ScanAsync(); } },
            new Cmd { Title = "Cleanup", Sub = "Find junk", Glyph = "", Keys = "Ctrl+2", Run = () => { w.Show(w.Cleanup); _ = w.Cleanup.ScanAsync(); } },
            new Cmd { Title = "Protection", Sub = "Adware, Defender, privacy", Glyph = "", Keys = "Ctrl+3", Run = () => { w.Show(w.Protection); _ = w.Protection.ScanAsync(); } },
            new Cmd { Title = "Performance", Sub = "Maintenance and startup apps", Glyph = "", Keys = "Ctrl+4", Run = () => { w.Show(w.Performance); _ = w.Performance.ScanAsync(); } },
            new Cmd { Title = "Applications", Sub = "Uninstall and update apps", Glyph = "", Keys = "Ctrl+5", Run = () => { w.Show(w.Apps); _ = w.Apps.ScanAsync(); } },
            new Cmd { Title = "My Clutter", Sub = "Large, duplicate and old files", Glyph = "", Keys = "Ctrl+6", Run = () => { w.Show(w.Clutter); _ = w.Clutter.ScanAsync(); } },
            new Cmd { Title = "Space Lens", Sub = "Map your disk", Glyph = "", Keys = "Ctrl+7", Run = () => w.Show(w.Lens) },
            new Cmd { Title = "Free up memory", Sub = "Trim idle apps' memory", Glyph = "", Run = async () => { var b = await Task.Run(() => Perf.FreeRam()); w.Info("Memory freed", $"Freed {Fmt.Bytes(b)}."); } },
            new Cmd { Title = "Flush DNS", Sub = "Clear the DNS cache", Glyph = "", Run = () => { Native.DnsFlushResolverCache(); w.Info("DNS flushed", "The DNS cache is empty."); } },
            new Cmd { Title = "Empty Recycle Bin", Sub = "Delete what's in the Recycle Bin", Glyph = "", Run = () => { var (s, n) = Fs.RecycleBinInfo(); w.Confirm("Empty the Recycle Bin?", $"{Fmt.Plural((int)n, "item")}, {Fmt.Bytes(s)}. This can't be undone.", "Empty", w.Cleanup.Info.Colors, () => { if (Fs.EmptyRecycleBin()) Prefs.Shared.Log("Recycle Bin", s); }, danger: true); } },
            new Cmd { Title = "Defender quick scan", Sub = "Run Microsoft Defender", Glyph = "", Run = () => { w.Show(w.Protection); if (w.Protection.Phase == Phase.Idle) _ = w.Protection.ScanAsync(); } },
            new Cmd { Title = "Privacy settings", Sub = "Turn off Windows tracking", Glyph = "", Run = () => { w.Show(w.Protection); if (w.Protection.Phase == Phase.Idle) _ = w.Protection.ScanAsync(); } },
            new Cmd { Title = "Check app updates", Sub = "winget", Glyph = "", Run = () => { w.Show(w.Apps); if (w.Apps.Phase == Phase.Idle) _ = w.Apps.ScanAsync(); } },
            new Cmd { Title = "Autopilot", Sub = "Scheduled care", Glyph = "", Keys = "Ctrl+9", Run = () => w.ShowSettings("autopilot") },
            new Cmd { Title = "Report a problem", Sub = "Write to the maker, with your app and Windows version filled in", Glyph = "\uEBE8", Run = () => Views.Feedback.Open(w, true) },
            new Cmd { Title = "Suggest an idea", Sub = "Tell the maker what would make Super PC better", Glyph = "\uEA80", Run = () => Views.Feedback.Open(w, false) },
            new Cmd { Title = "Control", Sub = "Choose what Super PC may check, clean and ask about", Glyph = "\uE9E9", Run = () => w.ShowSettings("control") },
            new Cmd { Title = "Clean app caches", Sub = "Choose what to clean in Chrome, Adobe, Discord and others", Glyph = "\uE7B8", Run = () => { w.Show(w.Cleanup); w.Cleanup.ShowByApp(true); if (!w.Cleanup.HasScanned) _ = w.Cleanup.ScanAsync(); } },
            new Cmd { Title = "Notifications", Sub = "Choose the pop-ups near the clock", Glyph = "\uEA8F", Run = () => w.ShowSettings("notify") },
            new Cmd { Title = "Language · اللغة", Sub = "English, Arabic", Glyph = "\uF2B7", Run = () => w.ShowSettings("general") },
            new Cmd { Title = "History", Sub = "What was cleaned, disk forecast", Glyph = "", Run = () => w.ShowSettings("history") },
            new Cmd { Title = "Toolbox", Sub = "Repairs and extra tools", Glyph = "", Keys = "Ctrl+8", Run = () => w.Show(w.Toolbox) },
            new Cmd { Title = "Crash Doctor", Sub = "Blue screens, power loss, apps that crash", Glyph = "\uEBE8", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("crash"); } },
            new Cmd { Title = "PC Timeline", Sub = "What changed and what went wrong", Glyph = "\uE81C", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("timeline"); } },
            new Cmd { Title = "Live Monitor", Sub = "CPU, graphics, network speed, drive temperature", Glyph = "\uE9D9", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("monitor"); } },
            new Cmd { Title = "Mini widget", Sub = "Show or hide the bar that stays on top", Glyph = "\uE7F4", Run = () => Views.MiniWidget.Set(!Prefs.Shared.Widget) },
            new Cmd { Title = "Sleeping apps", Sub = "Slow down background apps", Glyph = "\uE708", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("sleep"); } },
            new Cmd { Title = "Before & after", Sub = "Did it help? Startup time, memory, disk space", Glyph = "\uE9D2", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("proof"); } },
            new Cmd { Title = "Startup services & tasks", Sub = "Services and scheduled tasks from other companies", Glyph = "\uE7B5", Run = () => { w.Show(w.Performance); w.Performance.ShowTab("startup", "services"); } },
            new Cmd { Title = "Security checkup", Sub = "Firewall, UAC, SmartScreen, SMBv1, ransomware protection", Glyph = "", Run = () => { w.Show(w.Protection); w.Protection.ShowTab("security"); } },
            new Cmd { Title = "Registry & shortcuts", Sub = "Fix broken entries", Glyph = "", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("repair"); } },
            new Cmd { Title = "Win Fix", Sub = "Explorer, Store, Windows Update, printer, network", Glyph = "", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("winfix"); } },
            new Cmd { Title = "Internet Boost", Sub = "Faster or ad-blocking DNS", Glyph = "", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("dns"); } },
            new Cmd { Title = "Rescue Center", Sub = "Undo changes, restore points", Glyph = "", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("rescue"); } },
            new Cmd { Title = "System info", Sub = "Hardware, disk health, startup time", Glyph = "", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("system"); } },
            new Cmd { Title = "Auto shutdown", Sub = "Turn off the PC later", Glyph = "", Run = () => { w.Show(w.Toolbox); w.Toolbox.Open("shutdown"); } },
            new Cmd { Title = "Turbo Boost", Sub = "Game & work mode", Glyph = "", Run = () => { w.Show(w.Performance); w.Performance.ShowTab("power"); } },
            new Cmd { Title = "Ignore list", Sub = "Folders Super PC never touches", Glyph = "", Run = () => w.ShowSettings("ignore") },
            new Cmd { Title = "Settings", Sub = "Preferences", Glyph = "", Keys = "Ctrl+,", Run = () => w.ShowSettings("general") },
            new Cmd { Title = "Windows Storage settings", Sub = "Storage Sense", Glyph = "", Run = () => Fs.OpenUrl("ms-settings:storagesense") },
            new Cmd { Title = "Windows Update", Sub = "Drivers and Windows updates", Glyph = "", Run = () => Fs.OpenUrl("ms-settings:windowsupdate") },
            new Cmd { Title = "About Super PC", Sub = "Version and links", Glyph = "", Run = () => w.Show(w.About) },
        };

        public static void Open(MainWindow w)
        {
            var all = Commands(w);
            var list = new StackPanel();
            int sel = 0; List<Cmd> shown = all;
            void Fill(string q)
            {
                shown = string.IsNullOrWhiteSpace(q) ? all : all.Where(c => (c.Title + " " + c.Sub + (L.Arabic ? " " + L.Plain(c.Title) + " " + L.Plain(c.Sub) : "")).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                sel = Math.Min(sel, Math.Max(0, shown.Count - 1));
                list.Children.Clear();
                for (int i = 0; i < shown.Count; i++)
                {
                    var c = shown[i]; bool on = i == sel;
                    var row = Cols("auto", "*", "auto");
                    row.Add(Tile(c.Glyph, new[] { Violet, Pink }, 30).Col(0), V(0, T(c.Title, 14, FontWeights.SemiBold), T(c.Sub, 12, opacity: 0.55)).VCenter().M(12, 0, 0, 0).Col(1),
                            c.Keys == null ? null : T(c.Keys, 12, opacity: 0.45).VCenter().Col(2));
                    var b = new Border { Child = row, Padding = new Thickness(10, 7, 12, 7), CornerRadius = new CornerRadius(16), Background = on ? W(0.12) : System.Windows.Media.Brushes.Transparent, Cursor = Cursors.Hand };
                    b.MouseLeftButtonUp += (s, e) => { w.CloseOverlay(); c.Run(); };
                    list.Children.Add(b);
                }
                if (shown.Count == 0) list.Children.Add(T("No matching actions", 13, opacity: 0.5).M(12));
            }
            var box = SearchBox("Type an action…", q => { sel = 0; Fill(q); });
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down) { sel = Math.Min(shown.Count - 1, sel + 1); Fill(box.Text); e.Handled = true; }
                else if (e.Key == Key.Up) { sel = Math.Max(0, sel - 1); Fill(box.Text); e.Handled = true; }
                else if (e.Key == Key.Enter && shown.Count > 0) { var c = shown[sel]; w.CloseOverlay(); c.Run(); e.Handled = true; }
                else if (e.Key == Key.Escape) { w.CloseOverlay(); e.Handled = true; }
            };
            Fill("");
            var card = Glass(V(10, box, new ScrollViewer { Content = list, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }), 28, 14);
            card.Background = B("#F2141222");
            card.Width = 560; card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Top; card.Margin = new Thickness(300, 110, 0, 0);
            w.ShowOverlay(card);
            box.Dispatcher.BeginInvoke(new Action(() => { box.Focus(); Keyboard.Focus(box); }), System.Windows.Threading.DispatcherPriority.Input);
        }
    }
}
