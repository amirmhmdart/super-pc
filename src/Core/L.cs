using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace SuperPC.Core
{
    /// <summary>The app's language. The code is written in English; everything shown on screen passes through Tr(), which looks it up in
    /// Assets/ar.txt. Saved data (history, settings) stays in English, so switching languages changes old entries too.
    /// File format, one per line:  English => Arabic   with {0}, {1} for changing parts,
    /// or  @one|many => one|two|3-10|11-99|100+   for counted words, where # is the number.</summary>
    public static class L
    {
        public static bool Arabic { get; private set; }
        public static FlowDirection Flow => Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        public static CultureInfo Culture => Arabic ? Ar : CultureInfo.CurrentCulture;
        static readonly CultureInfo Ar = MakeArabic();

        sealed class Pattern { public Regex Rx; public string To, Must; public string[] Forms; public int Weight; public bool Dot; }
        static Dictionary<string, string> _exact; static List<Pattern> _patterns;
        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();
        /// <summary>English text that had no translation. Filled only when asked (the screen check).</summary>
        public static HashSet<string> Missing;

        static CultureInfo MakeArabic()
        {
            try { var c = (CultureInfo)new CultureInfo("ar-EG").Clone(); c.DateTimeFormat.Calendar = new GregorianCalendar(); return c; } catch { return CultureInfo.InvariantCulture; }
        }

        /// <summary>"auto" follows Windows' display language.</summary>
        public static void Use(string lang)
        {
            Arabic = lang == "ar" || (lang != "en" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar");
            lock (Cache) Cache.Clear();
            if (Arabic && _exact == null) Load();
        }

        static void Load()
        {
            var exact = new Dictionary<string, string>(); var pats = new List<Pattern>();
            using (var s = typeof(L).Assembly.GetManifestResourceStream("SuperPC.ar.txt"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                for (string line; (line = r.ReadLine()) != null;)
                {
                    int at = line.IndexOf(" => ", StringComparison.Ordinal); if (at < 1 || line[0] == ';') continue;
                    string en = line.Substring(0, at).Replace("\\n", "\n"), ar = line.Substring(at + 4).Trim().Replace("\\n", "\n");
                    if (en[0] == '@')
                    {
                        foreach (var w in en.Substring(1).Split('|').Distinct())
                            pats.Add(new Pattern { Rx = new Regex("^([\\d][\\d,.]*) " + Regex.Escape(w) + "$"), Must = w, Forms = ar.Split('|'), Weight = w.Length });
                    }
                    else if (en.Contains("{0}"))
                    {
                        var parts = Regex.Split(en, @"\{(\d)\}"); var rx = new StringBuilder("^"); string must = "";
                        for (int i = 0; i < parts.Length; i++)
                            if (i % 2 == 0) { rx.Append(Regex.Escape(parts[i])); if (parts[i].Length > must.Length) must = parts[i]; } else rx.Append("(?<a" + parts[i] + ">.+?)");
                        pats.Add(new Pattern { Rx = new Regex(rx.Append("$").ToString(), RegexOptions.Singleline), To = ar, Must = must, Dot = en.EndsWith("."), Weight = parts.Where((x, i) => i % 2 == 0).Sum(x => x.Length) });
                    }
                    else exact[en] = ar;
                }
            _patterns = pats.OrderByDescending(p => p.Weight).ToList(); _exact = exact;
        }

        /// <summary>For the screen: translated, and English left inside is kept reading left to right.</summary>
        public static string Tr(string s)
        {
            if (!Arabic || string.IsNullOrEmpty(s)) return s;
            lock (Cache)
            {
                if (Cache.TryGetValue(s, out var r)) return r;
                var core = s.Trim(); int head = s.IndexOf(core, StringComparison.Ordinal);
                r = Find(core, 0) ?? Parts(core);
                if (r != null && core.Length < s.Length) r = s.Substring(0, head) + r + s.Substring(head + core.Length);
                if (r == null) { r = s; if (Missing != null && Regex.IsMatch(s, "[A-Za-z]{3}") && !HasArabic(s)) Missing.Add(s); }
                r = Fence(r);
                if (Cache.Count > 4000) Cache.Clear();
                return Cache[s] = r;
            }
        }

        /// <summary>For screen readers, menus and lists: no invisible direction marks.</summary>
        public static string Plain(string s) => Arabic ? Regex.Replace(Tr(s) ?? "", "[\u202A\u202C\u200F]", "") : s;

        public static bool HasArabic(string s) { foreach (var c in s) if (c >= '\u0600' && c <= '\u06FF') return true; return false; }
        static string Fence(string s) => HasArabic(s) ? (s[0] == '\u200F' ? s : "\u200F" + s) : s;

        static string Find(string s, int depth)
        {
            if (_exact.TryGetValue(s, out var e)) return e;
            if (depth > 4 || s.IndexOf('\n') >= 0) return null;
            if (s.Length > 2 && s[s.Length - 1] == '.' && _exact.TryGetValue(s.Substring(0, s.Length - 1), out e)) return e + ".";
            if (Sentence.IsMatch(s))
            {
                // Several sentences that each have a translation beat one pattern that would swallow the rest.
                var bits = Sentence.Split(s).Select(b => Find(b, depth + 1)).ToArray();
                if (bits.All(b => b != null)) return string.Join(" ", bits);
            }
            var hit = Match(s, depth, true); if (hit != null) return hit;
            if (s.Length > 2 && s[s.Length - 1] == '.' && (hit = Find(s.Substring(0, s.Length - 1), depth + 1)) != null) return hit + ".";
            return Match(s, depth, false);
        }

        static readonly Regex Sentence = new Regex(@"(?<=[.!?…]) +(?=[A-Z])");

        /// <summary>strict: the changing parts may not contain a sentence end or a colon, which would mean the wrong pattern.</summary>
        static string Match(string s, int depth, bool strict)
        {
            foreach (var p in _patterns)
            {
                if (s.IndexOf(p.Must, StringComparison.Ordinal) < 0) continue;
                var m = p.Rx.Match(s); if (!m.Success) continue;
                if (p.Forms != null) return Count(m.Groups[1].Value, p.Forms);
                if (strict && s[s.Length - 1] == '.' && !p.Dot) continue; // the full stop is not part of a name
                if (strict && Enumerable.Range(0, 5).Any(i => Regex.IsMatch(m.Groups["a" + i].Value, @"[.!?:] "))) continue;
                return Regex.Replace(p.To, @"\{(\d)\}", x => { var a = m.Groups["a" + x.Groups[1].Value].Value; return Find(a, depth + 1) ?? Parts(a, depth + 1) ?? (HasArabic(a) || a.Length < 2 ? a : "\u202A" + a + "\u202C\u200F"); });
            }
            return null;
        }

        static string Count(string num, string[] f)
        {
            if (!double.TryParse(num, NumberStyles.Any, CultureInfo.InvariantCulture, out var v)) v = 11;
            int h = (int)v % 100;
            var t = v == 1 ? f[0] : v == 2 ? f[1] : v == Math.Floor(v) && h >= 3 && h <= 10 ? f[2] : v == Math.Floor(v) && h >= 11 ? f[3] : f[4];
            return t.Replace("#", num);
        }

        /// <summary>Joined text: lines, then "a · b", then sentences, then lists. Names and paths in between stay as they are.</summary>
        static string Parts(string s, int depth = 0)
        {
            if (depth > 4) return null;
            foreach (var (sep, join, all) in new[] { ("\n", "\n", false), ("  ·  ", "  ·  ", false), (" · ", " · ", false), (". ", " ", true), (", ", "، ", true), (" + ", " + ", true) })
            {
                if (s.IndexOf(sep, StringComparison.Ordinal) < 0) continue;
                var bits = sep == ". " ? Regex.Split(s, @"(?<=[.!?…]) +") : s.Split(new[] { sep }, StringSplitOptions.None); if (bits.Length < 2) continue;
                var tr = bits.Select(b => b == "" ? "" : Find(b, depth + 1) ?? Parts(b, depth + 1)).ToArray();
                if (tr.All(x => string.IsNullOrEmpty(x)) || (all && tr.Any(x => x == null))) continue;
                for (int i = 0; i < bits.Length; i++)
                    if (tr[i] == null)
                    {
                        tr[i] = HasArabic(bits[i]) || bits[i].Length < 2 ? bits[i] : "\u202A" + bits[i] + "\u202C\u200F";
                        if (Missing != null && sep != "\n" && Regex.IsMatch(bits[i], "[a-z]{3} [a-z]{2}")) Missing.Add(bits[i]);
                    }
                return string.Join(join, tr);
            }
            return null;
        }

        public static string Show(this DateTime d, string format) => d.ToString(format, Culture);
        public static string Day2(DateTime d) => Arabic ? Ar.DateTimeFormat.ShortestDayNames[(int)d.DayOfWeek] : d.ToString("ddd").Substring(0, 2);
    }
}
