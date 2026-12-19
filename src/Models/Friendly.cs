using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace SuperPC.Models
{
    /// <summary>Turns the names developers give startup entries, services and tasks into ones a person can recognise,
    /// with a hint only where the effect of switching it off is known.</summary>
    public static class Friendly
    {
        static readonly ConcurrentDictionary<string, string> Products = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The name a program gives itself, such as "Adobe Creative Cloud".</summary>
        static string Product(string exe) => string.IsNullOrEmpty(exe) ? "" : Products.GetOrAdd(exe, e =>
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(e);
                var s = !string.IsNullOrWhiteSpace(v.FileDescription) && !v.FileDescription.Contains(".") ? v.FileDescription : v.ProductName;
                return Regex.Replace(s ?? "", @"\s+|[®™]|\((R|TM)\)", " ", RegexOptions.IgnoreCase).Replace("  ", " ").Trim();
            }
            catch { return ""; }
        });

        static readonly (string match, string name, string hint)[] Known =
        {
            (@"^GoogleChromeAutoLaunch", "Google Chrome", "Opens Chrome in the background at sign-in. Off: Chrome still works as usual."),
            (@"^MicrosoftEdgeAutoLaunch", "Microsoft Edge", "Opens Edge in the background at sign-in. Off: Edge still works as usual."),
            (@"^OneDrive", "OneDrive", "Off: your files stop syncing until you open OneDrive."),
            (@"^(Dropbox|GoogleDriveFS)$", null, "Off: your files stop syncing until you open it."),
            (@"^(Steam|EpicGamesLauncher|EADM|GogGalaxy|RiotClient|Battle\.net)(?!.*update)", null, "Off: open it yourself when you want to play."),
            (@"^(Discord|com\.squirrel|Slack|Teams|WhatsApp|Telegram|Skype)", null, "Off: no messages until you open it."),
            (@"^(AdobeGCInvoker|Adobe-Genuine|AdobeGCClient)", "Adobe licence check", "Adobe uses it to check that its apps are genuine."),
            (@"^EADM$", "EA app", null),
            (@"^SecurityHealth$", "Windows Security icon", "Shows the shield near the clock. Windows Security keeps protecting you either way."),
            (@"CCXProcess", "Adobe Creative Cloud helper", null),
            (@"^IDMan$", "Internet Download Manager", null),
            (@"^GCC$", "GIGABYTE Control Center", null),
            (@"^ASC_PerformanceMonitor", "Advanced SystemCare: performance monitor", null),
            (@"^IObit .*Sale", "IObit sale offer", null),
            (@"PlatformExperienceHelper", "Google Chrome helper", null),
            (@"^NvDriverUpdateCheck", "NVIDIA driver update check", "Off: it stops looking for new graphics drivers by itself."),
            (@"^MicrosoftEdgeUpdate", "Microsoft Edge updater", "Off: Edge may stop updating by itself."),
        };

        public static (string name, string hint) Describe(string raw, string exe)
        {
            raw = (raw ?? "").Trim(); var product = Product(exe); string name = null, hint = null;
            foreach (var k in Known)
                if (Regex.IsMatch(raw, k.match, RegexOptions.IgnoreCase)) { name ??= k.name; hint ??= k.hint; }
            if (name == null && Regex.IsMatch(raw, "skip ?uac", RegexOptions.IgnoreCase))
            {
                name = Or(product, Clean(raw)) + ": skip the admin question";
                hint = "Lets it open as administrator without asking you. Off: Windows asks each time.";
            }
            if (name == null && Regex.IsMatch(raw, @"^Autorun for ", RegexOptions.IgnoreCase)) name = Or(product, raw);
            if (name == null) name = Clean(raw);
            // Codes such as GCC or WSA-Next say nothing; the program's own name usually does.
            if (name == Clean(raw) && !name.Contains(" ") && product.Length > name.Length && product.Length <= 40) name = product;
            if (hint == null && Regex.IsMatch(raw, "updat", RegexOptions.IgnoreCase)) hint = "Off: this app may stop updating by itself.";
            return (name, hint);
        }

        static string Or(string a, string b) => string.IsNullOrWhiteSpace(a) ? b : a;

        /// <summary>Drops IDs, versions and user names; puts spaces back into run-together words.</summary>
        static string Clean(string s)
        {
            var t = Regex.Replace(s, @"[_\- ]*\{[0-9A-F\-]{20,}\}|[_\-][0-9A-F]{16,}$|\s*\((One[ -]time|[^)]*\d+\.\d+[^)]*)\)", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"[-_ ]v?\d+(\.\d+)+$", "");
            if (!string.IsNullOrEmpty(Environment.UserName)) t = Regex.Replace(t, @"[_ (]+" + Regex.Escape(Environment.UserName) + @"\)?$", "", RegexOptions.IgnoreCase);
            t = t.Replace('_', ' ');
            if (!s.Contains(" ")) t = Regex.Replace(t, @"(?<=[a-z]{2})(?=[A-Z][a-z])", " ");
            t = t.Trim(' ', '-');
            return t.Length < 2 ? s : t;
        }
    }
}
