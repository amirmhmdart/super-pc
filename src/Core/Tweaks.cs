using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace SuperPC.Core
{
    /// <summary>One documented Windows privacy setting (the same registry values Settings and Group Policy write).
    /// "On" means the private choice. The previous value is remembered so every switch can be put back exactly.</summary>
    public sealed class Tweak
    {
        public string Id, Group, Title, Detail, Key, Value;
        public bool Machine;
        public int OnValue;
        public bool Recommended = true;
        RegistryKey Hive => Machine ? Registry.LocalMachine : Registry.CurrentUser;

        public bool IsOn
        {
            get
            {
                try { using var k = Hive.OpenSubKey(Key); return k?.GetValue(Value) is int v && v == OnValue; } catch { return false; }
            }
        }

        public (bool existed, int value) Current()
        {
            try
            {
                using var k = Hive.OpenSubKey(Key);
                var v = k?.GetValue(Value);
                if (v is int i) return (true, i);
            }
            catch { }
            return (false, 0);
        }

        public void Apply()
        {
            using var k = Hive.CreateSubKey(Key);
            k.SetValue(Value, OnValue, RegistryValueKind.DWord);
        }

        public void Revert(bool existed, int value)
        {
            using var k = Hive.CreateSubKey(Key);
            if (existed) k.SetValue(Value, value, RegistryValueKind.DWord);
            else k.DeleteValue(Value, false);
        }
    }

    public static class PrivacyTweaks
    {
        const string CDM = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

        public static readonly Tweak[] All =
        {
            // ---- Ads & suggestions ----
            new Tweak { Id = "adid", Group = "Ads & suggestions", Title = "Turn off advertising ID", Detail = "Apps can't use your ad ID to show personalised ads.",
                Key = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", Value = "Enabled", OnValue = 0 },
            new Tweak { Id = "tailored", Group = "Ads & suggestions", Title = "No tailored experiences", Detail = "Microsoft won't use diagnostic data for tips and ads.",
                Key = @"Software\Microsoft\Windows\CurrentVersion\Privacy", Value = "TailoredExperiencesWithDiagnosticDataEnabled", OnValue = 0 },
            new Tweak { Id = "startsugg", Group = "Ads & suggestions", Title = "No app suggestions in Start", Detail = "Stops promoted apps showing up in the Start menu.",
                Key = CDM, Value = "SystemPaneSuggestionsEnabled", OnValue = 0 },
            new Tweak { Id = "silentapps", Group = "Ads & suggestions", Title = "Stop silent app installs", Detail = "Windows won't quietly install sponsored apps.",
                Key = CDM, Value = "SilentInstalledAppsEnabled", OnValue = 0 },
            new Tweak { Id = "settingssugg", Group = "Ads & suggestions", Title = "No suggested content in Settings", Detail = "Hides promotions inside the Settings app.",
                Key = CDM, Value = "SubscribedContent-338393Enabled", OnValue = 0 },
            new Tweak { Id = "tips", Group = "Ads & suggestions", Title = "No tips and tricks notifications", Detail = "Fewer 'get the most out of Windows' pop-ups.",
                Key = CDM, Value = "SubscribedContent-338389Enabled", OnValue = 0 },
            new Tweak { Id = "lockads", Group = "Ads & suggestions", Title = "No fun facts on the lock screen", Detail = "Removes tips and ads from the lock screen.",
                Key = CDM, Value = "RotatingLockScreenOverlayEnabled", OnValue = 0 },
            new Tweak { Id = "welcome", Group = "Ads & suggestions", Title = "No 'finish setting up' screens", Detail = "Stops the welcome experience after updates.",
                Key = @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", Value = "ScoobeSystemSettingEnabled", OnValue = 0 },

            // ---- Search & AI ----
            new Tweak { Id = "bing", Group = "Search & AI", Title = "Keep Start search local", Detail = "Start menu searches don't go to Bing.",
                Key = @"Software\Policies\Microsoft\Windows\Explorer", Value = "DisableSearchBoxSuggestions", OnValue = 1 },
            new Tweak { Id = "copilot", Group = "Search & AI", Title = "Turn off Windows Copilot", Detail = "Hides the Copilot sidebar (policy setting).",
                Key = @"Software\Policies\Microsoft\Windows\WindowsCopilot", Value = "TurnOffWindowsCopilot", OnValue = 1 },
            new Tweak { Id = "recall", Group = "Search & AI", Title = "No Recall snapshots", Detail = "Windows won't save screenshots of your activity for Recall.",
                Key = @"Software\Policies\Microsoft\Windows\WindowsAI", Value = "DisableAIDataAnalysis", OnValue = 1 },

            // ---- Tracking ----
            new Tweak { Id = "tracklaunch", Group = "Tracking", Title = "Don't track app launches", Detail = "Start and search won't rank by apps you open.",
                Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", Value = "Start_TrackProgs", OnValue = 0, Recommended = false },
            new Tweak { Id = "lang", Group = "Tracking", Title = "Hide your language list from websites", Detail = "Sites can't read your installed languages.",
                Key = @"Control Panel\International\User Profile", Value = "HttpAcceptLanguageOptOut", OnValue = 1 },
            new Tweak { Id = "inking", Group = "Tracking", Title = "Stop typing & inking collection", Detail = "No implicit text and handwriting data for personalisation.",
                Key = @"Software\Microsoft\InputPersonalization", Value = "RestrictImplicitTextCollection", OnValue = 1 },
            new Tweak { Id = "feedback", Group = "Tracking", Title = "Never ask for feedback", Detail = "Windows stops feedback survey pop-ups.",
                Key = @"Software\Microsoft\Siuf\Rules", Value = "NumberOfSIUFInPeriod", OnValue = 0 },

            // ---- System (admin) ----
            new Tweak { Id = "activity", Group = "System (admin)", Title = "Turn off activity history", Detail = "Windows won't collect or upload your activity timeline.",
                Machine = true, Key = @"SOFTWARE\Policies\Microsoft\Windows\System", Value = "PublishUserActivities", OnValue = 0 },
            new Tweak { Id = "telemetry", Group = "System (admin)", Title = "Diagnostic data: required only", Detail = "Sends the minimum diagnostic data your edition allows.",
                Machine = true, Key = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", Value = "AllowTelemetry", OnValue = 1 },
            new Tweak { Id = "widgets", Group = "System (admin)", Title = "Turn off Widgets news feed", Detail = "Removes the news and interests board.",
                Machine = true, Key = @"SOFTWARE\Policies\Microsoft\Dsh", Value = "AllowNewsAndInterests", OnValue = 0, Recommended = false },
            new Tweak { Id = "cloudcontent", Group = "System (admin)", Title = "No consumer features", Detail = "Stops Windows adding third-party apps and links.",
                Machine = true, Key = @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", Value = "DisableWindowsConsumerFeatures", OnValue = 1 },
        };

        public static void RememberBefore(Tweak t)
        {
            var p = Prefs.Shared;
            if (p.TweakBackups.Any(b => b.Id == t.Id)) return;
            var (e, v) = t.Current();
            p.TweakBackups.Add(new TweakBackup { Id = t.Id, Existed = e, Value = v });
            p.Save();
        }

        public static TweakBackup Backup(string id) => Prefs.Shared.TweakBackups.FirstOrDefault(b => b.Id == id);

        public static void Forget(string id)
        {
            Prefs.Shared.TweakBackups.RemoveAll(b => b.Id == id);
            Prefs.Shared.Save();
        }
    }
}
