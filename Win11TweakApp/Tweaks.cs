using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Win11Tweak
{
    public class Tweak
    {
        public string Group { get; }
        public string Text { get; }
        public string Desc { get; }
        public bool Default { get; }
        public Action<Engine> Action { get; }

        public Tweak(string group, string text, bool isDefault, string desc, Action<Engine> action)
        {
            Group = group;
            Text = text;
            Default = isDefault;
            Desc = desc;
            Action = action;
        }
    }

    public static class Tweaks
    {
        const string CU = @"HKCU:\Software\Microsoft\Windows\CurrentVersion";
        const string Adv = CU + @"\Explorer\Advanced";
        const string Cdm = CU + @"\ContentDeliveryManager";
        const string Desktop = @"HKCU:\Control Panel\Desktop";
        const string UserPolicy = @"HKCU:\Software\Policies\Microsoft\Windows";
        const string Policy = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows";
        const string Control = @"HKLM:\SYSTEM\CurrentControlSet\Control";
        const string Firefox = @"HKLM:\SOFTWARE\Policies\Mozilla\Firefox";

        public static readonly IReadOnlyList<Tweak> All = new List<Tweak>
        {
            new Tweak("Bloatware", "Remove preinstalled apps", true,
                "Bing News/Weather, Clipchamp, Teams, Solitaire, Spotify, Office Hub, Phone Link, promoted games and more.", e =>
                e.RemoveApps(
                    "Microsoft.BingNews", "Microsoft.BingWeather", "Microsoft.BingSearch", "Microsoft.GetHelp", "Microsoft.Getstarted",
                    "Microsoft.MicrosoftOfficeHub", "Microsoft.MicrosoftSolitaireCollection", "Microsoft.People", "Microsoft.PowerAutomateDesktop",
                    "Microsoft.Todos", "Microsoft.WindowsFeedbackHub", "Microsoft.WindowsMaps", "Microsoft.ZuneVideo", "Microsoft.MixedReality.Portal",
                    "Microsoft.SkypeApp", "Microsoft.Wallet", "Microsoft.549981C3F5F10", "Microsoft.OutlookForWindows", "Microsoft.Windows.DevHome",
                    "Microsoft.YourPhone", "Microsoft.Messaging", "Microsoft.Office.OneNote", "Microsoft.3DBuilder", "Microsoft.Microsoft3DViewer",
                    "Clipchamp.Clipchamp", "MicrosoftTeams", "MSTeams", "MicrosoftCorporationII.MicrosoftFamily",
                    "SpotifyAB.SpotifyMusic", "Disney.*", "*CandyCrush*", "*Facebook*", "*Instagram*", "*TikTok*", "*Twitter*",
                    "AmazonVideo.PrimeVideo", "*LinkedIn*", "*Netflix*", "*king.com*", "*BubbleWitch*", "*MarchofEmpires*")),

            new Tweak("Bloatware", "Remove Xbox apps", false,
                "Not recommended if you play through Game Pass or use the Xbox Game Bar.", e =>
            {
                e.RemoveApps("Microsoft.XboxApp", "Microsoft.GamingApp", "Microsoft.XboxGamingOverlay", "Microsoft.XboxGameOverlay",
                             "Microsoft.XboxSpeechToTextOverlay", "Microsoft.Xbox.TCUI");
                e.DisableGameBarLinks();
            }),

            new Tweak("Bloatware", "Fix \"ms-gamebar\" popup without Game Bar", true,
                "Stops the \"get an app to open this ms-gamebar link\" window when a controller connects. Skipped if Game Bar is installed.",
                e => e.DisableGameBarLinks()),

            new Tweak("Bloatware", "Disable Copilot, Recall and Widgets", true,
                "Removes the Copilot app, blocks Recall snapshots and turns off the Widgets board.", e =>
            {
                e.RemoveApps("Microsoft.Copilot", "Microsoft.Windows.Ai.Copilot.Provider");
                e.SetReg(UserPolicy + @"\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                e.SetReg(Policy + @"\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                e.SetReg(Adv, "ShowCopilotButton", 0);
                e.SetReg(Policy + @"\WindowsAI", "DisableAIDataAnalysis", 1);
                e.SetReg(Policy + @"\WindowsAI", "AllowRecallEnablement", 0);
                e.SetReg(UserPolicy + @"\WindowsAI", "DisableAIDataAnalysis", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
            }),

            new Tweak("Bloatware", "Disable ads, tips and suggested apps", true,
                "No Start menu ads, \"suggestions\", silent app installs, welcome screens or advertising ID.", e =>
            {
                foreach (string name in new[]
                {
                    "ContentDeliveryAllowed", "FeatureManagementEnabled", "OemPreInstalledAppsEnabled", "PreInstalledAppsEnabled",
                    "PreInstalledAppsEverEnabled", "SilentInstalledAppsEnabled", "SoftLandingEnabled", "SystemPaneSuggestionsEnabled",
                    "RotatingLockScreenOverlayEnabled", "SubscribedContent-310093Enabled", "SubscribedContent-338387Enabled",
                    "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled", "SubscribedContent-338393Enabled",
                    "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled", "SubscribedContent-353698Enabled"
                })
                {
                    e.SetReg(Cdm, name, 0);
                }
                e.SetReg(CU + @"\AdvertisingInfo", "Enabled", 0);
                e.SetReg(Adv, "ShowSyncProviderNotifications", 0);
                e.SetReg(Adv, "Start_IrisRecommendations", 0);
                e.SetReg(CU + @"\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0);
                e.SetReg(Policy + @"\CloudContent", "DisableWindowsConsumerFeatures", 1);
                e.SetReg(UserPolicy + @"\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1);
            }),

            new Tweak("Privacy", "Disable telemetry and activity history", true,
                "Minimum diagnostic data, no activity history, feedback prompts or typing data. Stops the DiagTrack service.", e =>
            {
                e.SetReg(Policy + @"\DataCollection", "AllowTelemetry", 0);
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0);
                e.SetReg(Policy + @"\System", "EnableActivityFeed", 0);
                e.SetReg(Policy + @"\System", "PublishUserActivities", 0);
                e.SetReg(Policy + @"\System", "UploadUserActivities", 0);
                e.SetReg(CU + @"\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0);
                e.SetReg(@"HKCU:\Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0);
                e.SetReg(@"HKCU:\Software\Microsoft\Input\TIPC", "Enabled", 0);
                e.DisableService("DiagTrack");
                e.DisableService("dmwappushservice");
            }),

            new Tweak("Privacy", "Disable Bing web results in Start search", true,
                "Start menu search only finds local apps, files and settings.", e =>
            {
                e.SetReg(UserPolicy + @"\Explorer", "DisableSearchBoxSuggestions", 1);
                e.SetReg(CU + @"\Search", "BingSearchEnabled", 0);
                e.SetReg(CU + @"\SearchSettings", "IsDynamicSearchBoxEnabled", 0);
            }),

            new Tweak("Firefox", "Disable Firefox telemetry, studies, Pocket and sponsored content", true,
                "Set through official Firefox policies (see about:policies). Firefox will say it is \"managed by your organization\".", e =>
            {
                e.SetReg(Firefox, "DisableTelemetry", 1);
                e.SetReg(Firefox, "DisableFirefoxStudies", 1);
                e.SetReg(Firefox, "DisablePocket", 1);
                e.SetReg(Firefox, "DisableDefaultBrowserAgent", 1);
                e.SetReg(Firefox + @"\FirefoxHome", "SponsoredTopSites", 0);
                e.SetReg(Firefox + @"\FirefoxHome", "SponsoredPocket", 0);
                e.SetReg(Firefox + @"\FirefoxHome", "Pocket", 0);
                e.SetReg(Firefox + @"\UserMessaging", "ExtensionRecommendations", 0);
                e.SetReg(Firefox + @"\UserMessaging", "FeatureRecommendations", 0);
                e.SetReg(Firefox + @"\UserMessaging", "SkipOnboarding", 1);
                e.Log("   takes effect after restarting Firefox");
            }),

            new Tweak("Appearance", "Disable animations and visual effects", true,
                "Snappier interface. Font smoothing stays on, so text still looks sharp.", e =>
            {
                e.SetReg(CU + @"\Explorer\VisualEffects", "VisualFXSetting", 3);
                e.SetReg(Desktop, "UserPreferencesMask", new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00 }, RegistryValueKind.Binary);
                e.SetReg(Desktop, "FontSmoothing", "2");
                e.SetReg(Desktop + @"\WindowMetrics", "MinAnimate", "0");
                e.SetReg(Adv, "TaskbarAnimations", 0);
                e.SetReg(Adv, "ListviewAlphaSelect", 0);
                e.SetReg(Adv, "ListviewShadow", 0);
                e.SetReg(@"HKCU:\Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0);
                e.SetReg(@"HKCU:\Software\Microsoft\Windows\DWM", "AlwaysHibernateThumbnails", 0);
            }),

            new Tweak("Appearance", "Disable transparency", true,
                "Solid taskbar, Start menu and window backgrounds.",
                e => e.SetReg(CU + @"\Themes\Personalize", "EnableTransparency", 0)),

            new Tweak("Appearance", "Instant menus and faster startup apps", true,
                "Removes the menu show delay and the delay before startup apps launch after sign-in.", e =>
            {
                e.SetReg(Desktop, "MenuShowDelay", "0");
                e.SetReg(CU + @"\Explorer\Serialize", "StartupDelayInMSec", 0);
            }),

            new Tweak("Appearance", "Clean taskbar", true,
                "Search shown as an icon; hides the Task View and Chat buttons.", e =>
            {
                e.SetReg(CU + @"\Search", "SearchboxTaskbarMode", 1);
                e.SetReg(Adv, "ShowTaskViewButton", 0);
                e.SetReg(Adv, "TaskbarMn", 0);
            }),

            new Tweak("Appearance", "Left-align the taskbar", false,
                "Start button in the corner, like Windows 10.",
                e => e.SetReg(Adv, "TaskbarAl", 0)),

            new Tweak("Appearance", "Explorer: classic context menu, file extensions, open to This PC", true,
                "Full right-click menu without \"Show more options\" and file extensions always visible.", e =>
            {
                e.CreateKey(@"HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32");
                e.SetReg(Adv, "HideFileExt", 0);
                e.SetReg(Adv, "LaunchTo", 1);
            }),

            new Tweak("Lock screen", "Skip the lock screen", true,
                "Go straight to sign-in after boot and after Win+L. Also disables the lock screen camera.", e =>
            {
                e.SetReg(Policy + @"\Personalization", "NoLockScreen", 1);
                e.SetReg(Policy + @"\Personalization", "NoLockScreenCamera", 1);
            }),

            new Tweak("Lock screen", "No Windows Spotlight, tips or fun facts", true,
                "Keeps your own static picture instead of rotating Microsoft images and promo text.", e =>
            {
                e.SetReg(Cdm, "RotatingLockScreenEnabled", 0);
                e.SetReg(Cdm, "RotatingLockScreenOverlayEnabled", 0);
                e.SetReg(Cdm, "SubscribedContent-338387Enabled", 0);
                e.SetReg(CU + @"\Lock Screen", "SlideshowEnabled", 0);
            }),

            new Tweak("Lock screen", "Hide notifications on the lock screen", true,
                "Messages and e-mails are not visible while the PC is locked.", e =>
            {
                e.SetReg(CU + @"\PushNotifications", "LockScreenToastEnabled", 0);
                e.SetReg(CU + @"\Notifications\Settings", "NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK", 0);
                e.SetReg(CU + @"\Notifications\Settings", "NOC_GLOBAL_SETTING_ALLOW_CRITICAL_TOASTS_ABOVE_LOCK", 0);
            }),

            new Tweak("Lock screen", "Sign-in screen without blur", true,
                "Sharp background picture behind the PIN / password box.",
                e => e.SetReg(Policy + @"\System", "DisableAcrylicBackgroundOnLogon", 1)),

            new Tweak("Lock screen", "Hide account e-mail on the sign-in screen", true,
                "Your e-mail address is not shown to anyone looking at the screen.",
                e => e.SetReg(Policy + @"\System", "BlockUserFromShowingAccountDetailsOnSignin", 1)),

            new Tweak("Lock screen", "Do not require a password after sleep", false,
                "Less secure: the PC wakes straight to the desktop.", e =>
            {
                const string key = @"HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings\0e796bdb-100d-47d6-a2d5-f7d2daa51f51";
                e.SetReg(key, "ACSettingIndex", 0);
                e.SetReg(key, "DCSettingIndex", 0);
            }),

            new Tweak("Graphics & displays", "NVIDIA + multiple monitors: disable MPO", false,
                "Fixes black screens, flicker and driver crashes (0x116) with mixed refresh rates. Takes effect after restart.", e =>
            {
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5);
                e.Log("   MPO disabled, takes effect after restart");
            }),

            new Tweak("Performance", "Ultimate Performance power plan", true,
                "CPU minimum 100 %, no core parking, no USB selective suspend. Drains laptop batteries faster.",
                e => e.UltimatePowerPlan()),

            new Tweak("Performance", "Disable Game DVR background recording", true,
                "Stops background capture in games. Game Mode stays on.", e =>
            {
                e.SetReg(@"HKCU:\System\GameConfigStore", "GameDVR_Enabled", 0);
                e.SetReg(CU + @"\GameDVR", "AppCaptureEnabled", 0);
                e.SetReg(Policy + @"\GameDVR", "AllowGameDVR", 0);
            }),

            new Tweak("Performance", "Disable unneeded services", true,
                "Error reporting, Maps, Fax, Retail Demo and Windows Media Player network sharing.", e =>
            {
                e.DisableService("WerSvc");
                e.DisableService("MapsBroker");
                e.DisableService("RetailDemo");
                e.DisableService("Fax");
                e.DisableService("WMPNetworkSvc");
            }),

            new Tweak("Performance", "Block Store apps from running in the background", false,
                "Saves resources, but notifications from those apps may arrive late.", e =>
            {
                e.SetReg(Policy + @"\AppPrivacy", "LetAppsRunInBackground", 2);
                e.SetReg(CU + @"\BackgroundAccessApplications", "GlobalUserDisabled", 1);
            }),

            new Tweak("Performance", "Prioritize games and foreground apps", true,
                "Tunes the CPU, GPU and multimedia schedulers for games and keeps Game Mode on.", e =>
            {
                const string mm = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                e.SetReg(mm, "SystemResponsiveness", 0);
                e.SetReg(mm, "NetworkThrottlingIndex", -1);
                e.SetReg(mm + @"\Tasks\Games", "GPU Priority", 8);
                e.SetReg(mm + @"\Tasks\Games", "Priority", 6);
                e.SetReg(mm + @"\Tasks\Games", "Scheduling Category", "High");
                e.SetReg(mm + @"\Tasks\Games", "SFIO Priority", "High");
                e.SetReg(Control + @"\PriorityControl", "Win32PrioritySeparation", 38);
                e.SetReg(@"HKCU:\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
            }),

            new Tweak("Performance", "Hardware-accelerated GPU scheduling, no power throttling", true,
                "Needs a recent GPU and driver. Turn off if you get GPU driver crashes.", e =>
            {
                e.SetReg(Control + @"\GraphicsDrivers", "HwSchMode", 2);
                e.SetReg(Control + @"\Power\PowerThrottling", "PowerThrottlingOff", 1);
            }),

            new Tweak("Performance", "Faster file system", true,
                "Stops NTFS from writing a \"last accessed\" timestamp on every file read.",
                e => e.SetReg(Control + @"\FileSystem", "NtfsDisableLastAccessUpdate", unchecked((int)0x80000001))),

            new Tweak("Performance", "Disable SysMain (Superfetch)", false,
                "Only for PCs with SSDs only; on hard drives it slows app launches.",
                e => e.DisableService("SysMain")),

            new Tweak("Performance", "Disable search indexing", false,
                "Less disk activity, but file search becomes slower.",
                e => e.DisableService("WSearch")),

            new Tweak("Performance", "Clean temporary files", true,
                "Empties the user and Windows TEMP folders. Files in use are skipped.",
                e => e.CleanTemp())
        };
    }
}
