using System;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SuperPC.Core;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    /// <summary>"Report a problem" and "Suggest an idea". It writes the email to the maker, details included, and opens it in the user's
    /// own mail. Super PC holds no mail password and sends nothing by itself, so the last click is always the user's.</summary>
    public static class Feedback
    {
        public const string Email = "amir.dev.apps@gmail.com";
        static string _device;

        /// <summary>Make and model only. Never the PC's name or the user's name.</summary>
        static string Device()
        {
            if (_device != null) return _device;
            try
            {
                using var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem");
                foreach (ManagementObject o in s.Get()) return _device = $"{o["Manufacturer"]} {o["Model"]}".Trim();
            }
            catch { }
            return _device = "Unknown";
        }

        public static string Details() => $"App: Super PC\r\nVersion: {Updater.Current.ToString(3)}\r\nDevice: {Device()}\r\nSystem: {Sys.WindowsName}\r\nLanguage: {(L.Arabic ? "Arabic" : "English")}";

        public static string Subject(bool problem) => $"Super PC {Updater.Current.ToString(3)} · {(problem ? "Problem" : "Idea")}";
        public static string Body(string text, string details) => text.Trim() + (details == null ? "" : "\r\n\r\n----------\r\n" + details);

        public static string MailLink(bool problem, string body) => $"mailto:{Email}?subject={Uri.EscapeDataString(Subject(problem))}&body={Uri.EscapeDataString(body)}";
        public static string GmailLink(bool problem, string body) => $"https://mail.google.com/mail/?view=cm&fs=1&to={Email}&su={Uri.EscapeDataString(Subject(problem))}&body={Uri.EscapeDataString(body)}";

        public static async void Open(MainWindow w, bool problem)
        {
            var details = await Task.Run(() => Details());
            string text = ""; bool include = true;

            void Show()
            {
                var box = new TextBox
                {
                    Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 130, MaxLength = 3000,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, FontSize = 14, FontFamily = K.Font, Padding = new Thickness(2),
                };
                AutomationName(box, "Your message");
                var hint = T(problem ? "What happened, and what did you expect?" : "What would make Super PC better for you?", 14, opacity: 0.4).M(5, 2, 0, 0); hint.IsHitTestVisible = false;
                hint.Visibility = text == "" ? Visibility.Visible : Visibility.Collapsed;
                var field = new Grid(); field.Children.Add(box); field.Children.Add(hint);

                var mail = Primary("Email", ModuleInfo.About.Colors, () => Send(false), "\uE715"); var gmail = Ghost("Gmail", () => Send(true));
                void Ready() { bool ok = !string.IsNullOrWhiteSpace(text); mail.IsEnabled = ok; gmail.IsEnabled = ok; }
                box.TextChanged += (s, e) => { text = box.Text; hint.Visibility = text == "" ? Visibility.Visible : Visibility.Collapsed; Ready(); };
                Ready();

                void Send(bool web)
                {
                    var body = Body(text, include ? details : null); w.CloseOverlay();
                    if (web) { Fs.OpenUrl(GmailLink(problem, body)); return; }
                    var url = MailLink(problem, body);
                    if (url.Length > 1900) // Windows cuts longer links, and Arabic letters take six characters each
                    {
                        try { Clipboard.SetText(body); } catch { Fs.OpenUrl(GmailLink(problem, body)); return; }
                        Fs.OpenUrl(MailLink(problem, ""));
                        w.Info("Paste your message", "It's too long to fill in by itself, so it was copied. Press Ctrl+V in the email.");
                    }
                    else Fs.OpenUrl(url);
                }

                var info = T(details, 12.5, opacity: include ? 0.75 : 0.3, wrap: TextWrapping.Wrap); info.FlowDirection = FlowDirection.LeftToRight;
                var sw = Switch(include, on => { include = on; Show(); }, ModuleInfo.About.Colors); AutomationName(sw, "Add these details");
                var head = Cols("*", "auto"); head.Add(V(1, T("Add these details", 13.5, FontWeights.SemiBold), T("They help find the cause. Nothing else is added.", 12, opacity: 0.55)).Col(0), sw.Col(1));

                var kinds = H(8, K.Tab("Problem", problem, () => { problem = true; Show(); }, ModuleInfo.About.Colors, "fb"), K.Tab("Idea", !problem, () => { problem = false; Show(); }, ModuleInfo.About.Colors, "fb"));
                var card = Glass(V(14, T("Write to the maker", 20, FontWeights.Bold), kinds, Glass(field, 16, 12), Glass(V(10, head, info), 16, 14),
                    T("Opens your email with everything filled in, to " + Email + ". You press Send.", 12.5, opacity: 0.6, wrap: TextWrapping.Wrap),
                    H(10, Ghost("Cancel", w.CloseOverlay), gmail, mail).Let(p => { p.HorizontalAlignment = HorizontalAlignment.Right; return p; })), 22, 26);
                card.Background = B("#F6141222"); card.Width = 560; card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center;
                w.ShowOverlay(card);
                box.Loaded += (s, e) => { box.Focus(); box.CaretIndex = box.Text.Length; };
            }
            Show();
        }
    }
}
