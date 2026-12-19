using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static SuperPC.UI.K;

namespace SuperPC.UI
{
    public enum Phase { Idle, Scanning, Results, Working, Done }

    public sealed class ModuleInfo
    {
        public string Id, Title, Headline, Blurb, Art, Glyph;
        public string[] Colors;
        public (string glyph, string text)[] Features;

        public static readonly ModuleInfo SmartCare = new ModuleInfo
        {
            Id = "smart", Title = "Smart Care", Art = "smart_care", Glyph = "", Colors = new[] { Violet, Pink },
            Headline = "Everything your PC needs, in one scan",
            Blurb = "Cleanup, protection, speed, apps and clutter — checked together, with one button to fix what's safe.",
            Features = new[] { ("", "One-click care"), ("", "Safety checks"), ("", "Speed tips") },
        };
        public static readonly ModuleInfo Cleanup = new ModuleInfo
        {
            Id = "cleanup", Title = "Cleanup", Art = "cleanup", Glyph = "", Colors = new[] { Mint, Teal },
            Headline = "Clear out the junk you never see",
            Blurb = "Temp files, browser and app caches, crash reports, Windows Update leftovers and developer junk. Apps rebuild these automatically.",
            Features = new[] { ("", "App caches"), ("", "Browsers"), ("", "Update leftovers") },
        };
        public static readonly ModuleInfo Protection = new ModuleInfo
        {
            Id = "protection", Title = "Protection", Art = "protection", Glyph = "", Colors = new[] { Sky, Aqua },
            Headline = "Keep your PC private and adware-free",
            Blurb = "Checks startup entries and scheduled tasks for adware, runs a Microsoft Defender scan, wipes browsing traces and switches off Windows tracking.",
            Features = new[] { ("", "Adware check"), ("", "Privacy"), ("", "Windows tracking") },
        };
        public static readonly ModuleInfo Performance = new ModuleInfo
        {
            Id = "performance", Title = "Performance", Art = "performance", Glyph = "", Colors = new[] { Amber, Coral },
            Headline = "Make your PC feel fast again",
            Blurb = "Free up memory, manage startup apps, run Windows maintenance and spot the apps slowing you down.",
            Features = new[] { ("", "Free up RAM"), ("", "Startup apps"), ("", "Maintenance") },
        };
        public static readonly ModuleInfo Applications = new ModuleInfo
        {
            Id = "apps", Title = "Applications", Art = "applications", Glyph = "", Colors = new[] { Sky, Violet },
            Headline = "Uninstall and update apps completely",
            Blurb = "Remove apps along with the files and registry keys they leave behind, clear out Store bloatware and update everything in one go.",
            Features = new[] { ("", "Uninstaller"), ("", "Updater"), ("", "Leftovers") },
        };
        public static readonly ModuleInfo Clutter = new ModuleInfo
        {
            Id = "clutter", Title = "My Clutter", Art = "clutter", Glyph = "", Colors = new[] { Lilac, Peach },
            Headline = "Find big, old and duplicate files",
            Blurb = "Large files you forgot about, duplicate copies, old installers and empty folders — all sent safely to the Recycle Bin.",
            Features = new[] { ("", "Large files"), ("", "Duplicates"), ("", "Old installers") },
        };
        public static readonly ModuleInfo SpaceLens = new ModuleInfo
        {
            Id = "lens", Title = "Space Lens", Art = "space_lens", Glyph = "", Colors = new[] { Aqua, Magenta },
            Headline = "See what's taking up your disk",
            Blurb = "An interactive map of your storage. Click through folders to find what's huge.",
            Features = new[] { ("", "Storage map"), ("", "Drill down"), ("", "Reveal") },
        };
        public static readonly ModuleInfo Toolbox = new ModuleInfo
        {
            Id = "toolbox", Title = "Toolbox", Art = "settings", Glyph = "", Colors = new[] { Teal, Sky },
            Headline = "Repairs, speed and peace of mind", Blurb = "Registry and shortcut repair, Win Fix, Internet Boost, Rescue Center, system info and more.",
            Features = new[] { ("", "Repair"), ("", "Internet Boost"), ("", "Rescue Center") },
        };
        public static readonly ModuleInfo Settings = new ModuleInfo { Id = "settings", Title = "Settings", Art = "settings", Glyph = "", Colors = new[] { Violet, Sky } };
        public static readonly ModuleInfo About = new ModuleInfo { Id = "about", Title = "About", Art = "logo_a", Glyph = "", Colors = new[] { Violet, Pink } };
        public static readonly ModuleInfo Autopilot = new ModuleInfo { Id = "autopilot", Title = "Autopilot", Art = "automation", Glyph = "", Colors = new[] { Violet, Aqua } };

        public static readonly ModuleInfo[] Tools = { Cleanup, Protection, Performance, Applications, Clutter, SpaceLens, Toolbox };
    }

    /// <summary>A module screen. Like a SwiftUI view, it re-renders from its state with Render().</summary>
    public abstract class ModuleView : ContentControl
    {
        public ModuleInfo Info;
        public Phase Phase = Phase.Idle;
        public MainWindow Main => (MainWindow)Application.Current.MainWindow;
        public virtual string Badge => null;
        protected ModuleView(ModuleInfo info) { Info = info; Focusable = false; }

        string _lastKey;
        public void Render()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(Render); return; }
            var c = Build();
            var key = Phase.ToString();
            Content = c;
            if (key != _lastKey && c is UIElement e) Motion.FadeIn(e);
            _lastKey = key;
            Main?.RefreshSidebar();
        }

        protected abstract UIElement Build();
        public virtual void OnShown() { }

        public void Go(Phase p) { Phase = p; Render(); }

        protected void Ui(Action a) => Dispatcher.Invoke(a);
    }
}
