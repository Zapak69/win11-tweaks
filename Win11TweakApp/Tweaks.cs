using System;
using System.Collections.Generic;
using System.Linq;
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
        public Need Needs { get; }
        public bool First { get; }

        public Tweak(string group, string text, bool isDefault, string desc, Action<Engine> action, Need needs = Need.None, bool first = false)
        {
            Group = group;
            Text = text;
            Default = isDefault;
            Desc = desc;
            Action = action;
            Needs = needs;
            First = first;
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
        const string Edge = @"HKLM:\SOFTWARE\Policies\Microsoft\Edge";
        const string Cpu = "54533251-82be-4824-96c1-47b60b740d00";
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
            }, Need.NotDualX3D),

            new Tweak("Bloatware", "Uninstall OneDrive", false,
                "Removes the app and its entry in Explorer. Files in your OneDrive folder stay. Skipped if it backs up your Desktop or Documents.",
                e => e.UninstallOneDrive()),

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

            new Tweak("Bloatware", "No Microsoft 365 ads in Settings", true,
                "Removes the Microsoft 365 and account offers from the Settings home page.",
                e => e.SetReg(Policy + @"\CloudContent", "DisableConsumerAccountStateContent", 1)),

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

            new Tweak("Privacy", "Disable speech, typing and app launch tracking", true,
                "No online speech recognition (voice typing uses it), no inking and typing data, no list of most used apps.", e =>
            {
                e.SetReg(@"HKCU:\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0);
                e.SetReg(@"HKCU:\Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1);
                e.SetReg(@"HKCU:\Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1);
                e.SetReg(@"HKCU:\Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0);
                e.SetReg(@"HKCU:\Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0);
                e.SetReg(Adv, "Start_TrackProgs", 0);
            }),

            new Tweak("Privacy", "Disable telemetry scheduled tasks", true,
                "Turns off the Customer Experience, Compatibility Appraiser, Feedback and Autochk data collection tasks.", e =>
            {
                foreach (string task in new[]
                {
                    @"Customer Experience Improvement Program\Consolidator",
                    @"Customer Experience Improvement Program\UsbCeip",
                    @"Application Experience\Microsoft Compatibility Appraiser",
                    @"Application Experience\Microsoft Compatibility Appraiser Exp",
                    @"Application Experience\ProgramDataUpdater",
                    @"Feedback\Siuf\DmClient",
                    @"Feedback\Siuf\DmClientOnScenarioDownload",
                    @"Autochk\Proxy"
                })
                {
                    e.DisableTask(@"\Microsoft\Windows\" + task);
                }
            }),

            new Tweak("Privacy", "Turn off location services", false,
                "Apps and Windows cannot see your location. Maps, weather and automatic time zone stop using it.",
                e => e.SetReg(Policy + @"\LocationAndSensors", "DisableLocation", 1)),

            new Tweak("Privacy", "Turn off Find My Device", false,
                "The PC no longer reports its location to your Microsoft account. You cannot locate it if it gets lost.",
                e => e.SetReg(@"HKLM:\SOFTWARE\Policies\Microsoft\FindMyDevice", "AllowFindMyDevice", 0)),

            new Tweak("Edge & AI", "Disable Edge ads, news and shopping offers", true,
                "No news feed, sponsored links, shopping assistant or rewards. Edge will say it is \"managed by your organization\".", e =>
            {
                e.SetReg(Edge, "NewTabPageContentEnabled", 0);
                e.SetReg(Edge, "NewTabPageHideDefaultTopSites", 1);
                e.SetReg(Edge, "EdgeShoppingAssistantEnabled", 0);
                e.SetReg(Edge, "TabServicesEnabled", 0);
                e.SetReg(Edge, "AlternateErrorPagesEnabled", 0);
                e.SetReg(Edge, "UserFeedbackAllowed", 0);
                e.SetReg(Edge, "ShowRecommendationsEnabled", 0);
                e.SetReg(Edge, "WalletDonationEnabled", 0);
                e.SetReg(Edge, "HideFirstRunExperience", 1);
                e.SetReg(Edge, "ShowMicrosoftRewards", 0);
                e.SetReg(Edge, "DefaultBrowserSettingEnabled", 0);
                e.SetReg(Edge, "DefaultBrowserSettingsCampaignEnabled", 0);
                e.SetReg(Edge, "SpotlightExperiencesAndRecommendationsEnabled", 0);
                e.SetReg(Edge, "ShowAcrobatSubscriptionButton", 0);
            }),

            new Tweak("Edge & AI", "Stop Edge from running in the background", true,
                "No startup boost and no background processes after you close the browser.", e =>
            {
                e.SetReg(Edge, "StartupBoostEnabled", 0);
                e.SetReg(Edge, "BackgroundModeEnabled", 0);
            }),

            new Tweak("Edge & AI", "Disable Copilot and AI in Edge", true,
                "Removes the sidebar with Copilot, page reading, AI history search, AI themes and writing help.", e =>
            {
                e.SetReg(Edge, "CopilotCDPPageContext", 0);
                e.SetReg(Edge, "CopilotPageContext", 0);
                e.SetReg(Edge, "HubsSidebarEnabled", 0);
                e.SetReg(Edge, "Microsoft365CopilotChatIconEnabled", 0);
                e.SetReg(Edge, "EdgeEntraCopilotPageContext", 0);
                e.SetReg(Edge, "EdgeHistoryAISearchEnabled", 0);
                e.SetReg(Edge, "ComposeInlineEnabled", 0);
                e.SetReg(Edge, "GenAILocalFoundationalModelSettings", 1);
                e.SetReg(Edge, "NewTabPageBingChatEnabled", 0);
                e.SetReg(Edge, "BuiltInAIAPIsEnabled", 0);
                e.SetReg(Edge, "AIGenThemesEnabled", 0);
                e.SetReg(Edge, "ShareBrowsingHistoryWithCopilotSearchAllowed", 0);
            }),

            new Tweak("Edge & AI", "Disable AI in Paint and Notepad", false,
                "Removes Cocreator, generative fill and erase, background removal and the Notepad writing tools.", e =>
            {
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableCocreator", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeFill", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableImageCreator", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeErase", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableRemoveBackground", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Policies\WindowsNotepad", "DisableAIFeatures", 1);
            }),

            new Tweak("Edge & AI", "Start the Windows AI service only on demand", true,
                "The AI Fabric service no longer starts with Windows. Apps that need it can still start it.",
                e => e.SetService("WSAIFabricSvc", 3)),

            new Tweak("Firefox", "Disable Firefox telemetry and sponsored content", true,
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

            new Tweak("Appearance", "End task in the taskbar menu", true,
                "Right-click a taskbar icon to close a frozen app without opening Task Manager.",
                e => e.SetReg(Adv + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1)),

            new Tweak("Appearance", "Taskbar click opens the last active window", false,
                "For apps with several windows. Click again to switch to the next one, hover to see them all.",
                e => e.SetReg(Adv, "LastActiveClick", 1)),

            new Tweak("Appearance", "Hide Recommended in the Start menu", false,
                "Removes the section with recent files and suggestions. Some Windows builds ignore this setting.",
                e => e.SetReg(UserPolicy + @"\Explorer", "HideRecommendedSection", 1)),

            new Tweak("Appearance", "Hide Phone Link in the Start menu", false,
                "Removes the phone panel next to the Start menu.",
                e => e.SetReg(CU + @"\Start\Companions\Microsoft.YourPhone_8wekyb3d8bbwe", "IsEnabled", 0)),

            new Tweak("Appearance", "Dark mode", false,
                "Dark theme for Windows and for apps that support it.", e =>
            {
                e.SetReg(CU + @"\Themes\Personalize", "AppsUseLightTheme", 0);
                e.SetReg(CU + @"\Themes\Personalize", "SystemUsesLightTheme", 0);
            }),

            new Tweak("Appearance", "Show seconds in the taskbar clock", false,
                "The clock then updates every second, which uses slightly more power.",
                e => e.SetReg(Adv, "ShowSecondsInSystemClock", 1)),

            new Tweak("File Explorer", "Compact view", true,
                "Less space between files and folders, so more of them fit on the screen. Same as View > Compact view.",
                e => e.SetReg(Adv, "UseCompactMode", 1)),

            new Tweak("File Explorer", "Show file name extensions", true,
                "Always shows .exe, .pdf, .jpg and so on, which also makes disguised files easier to spot.",
                e => e.SetReg(Adv, "HideFileExt", 0)),

            new Tweak("File Explorer", "Show hidden files", true,
                "Shows hidden files and folders. Protected system files stay hidden.",
                e => e.SetReg(Adv, "Hidden", 1)),

            new Tweak("File Explorer", "Open to This PC", true,
                "New Explorer windows start with your drives instead of Home.",
                e => e.SetReg(Adv, "LaunchTo", 1)),

            new Tweak("File Explorer", "Classic context menu", true,
                "Full right-click menu without \"Show more options\".",
                e => e.CreateKey(@"HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32")),

            new Tweak("File Explorer", "Hide Home and Gallery", false,
                "Removes both items from the left pane. This PC and your folders stay.", e =>
            {
                e.SetReg(@"HKCU:\Software\Classes\CLSID\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}", "System.IsPinnedToNameSpaceTree", 0);
                e.SetReg(@"HKCU:\Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}", "System.IsPinnedToNameSpaceTree", 0);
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

            new Tweak("Graphics & displays", "Disable multi-plane overlay (MPO)", false,
                "Fixes black screens, flicker and driver crashes with several monitors or mixed refresh rates. For any graphics card.", e =>
            {
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5);
                e.SetReg(Control + @"\GraphicsDrivers", "DisableOverlays", 1);
                e.Log("   MPO disabled, takes effect after restart");
            }),

            new Tweak("AMD", "Disable the AMD user experience program", true,
                "Stops the service that sends usage data to AMD. The driver and AMD Software keep working.",
                e => e.DisableService("AUEPLauncher"), Need.Amd),

            new Tweak("AMD", "Disable ULPS on AMD graphics", false,
                "Keeps the card out of its deepest sleep state. Can fix black screens and wake-up problems, uses more power when idle.", e =>
            {
                foreach (Gpu gpu in e.Hw.Gpus.Where(g => g.Vendor == "AMD" && g.Key != null))
                {
                    e.SetReg(gpu.Key, "EnableUlps", 0);
                    if (Reg.TryGet(gpu.Key, "EnableUlps_NA", out object _, out RegistryValueKind _)) e.SetReg(gpu.Key, "EnableUlps_NA", "0");
                }
            }, Need.AmdGpu),

            new Tweak("AMD", "Keep games on the 3D V-Cache cores", true,
                "For Ryzen X3D with two chiplets: Balanced power plan, 3D V-Cache service and Game Mode on. Needs Xbox Game Bar.", e =>
            {
                e.BalancedPowerPlan();
                if (Reg.KeyExists(@"HKLM:\SYSTEM\CurrentControlSet\Services\amd3dvcacheSvc")) e.SetService("amd3dvcacheSvc", 2);
                else e.Log("   ! the 3D V-Cache service is missing, install the AMD chipset driver");
                e.SetReg(@"HKCU:\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
            }, Need.DualX3D, true),

            new Tweak("Intel", "Disable Intel telemetry", true,
                "Stops the usage report services installed with Intel Driver & Support Assistant and Arc software.", e =>
            {
                e.DisableService("ESRV_SVC_QUEENCREEK");
                e.DisableService("USER_ESRV_SVC_QUEENCREEK");
                e.DisableService("SystemUsageReportSvc_QUEENCREEK");
                e.DisableService("ESRV_SVC_WILLAMETTE");
            }, Need.Intel),

            new Tweak("Intel", "Lower idle power on Intel Arc cards", false,
                "Sets PCI Express link power saving to maximum. ASPM also has to be enabled in the BIOS.",
                e => e.SetPowerValue("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5", 2, "AC", "DC"), Need.IntelArc),

            new Tweak("Performance", "Ultimate Performance power plan", false,
                "CPU minimum 100 %, no core parking, no USB selective suspend. Uses more power and most PCs gain little.",
                e => e.UltimatePowerPlan(), Need.NotDualX3D, true),

            new Tweak("Performance", "Disable Game DVR background recording", true,
                "Stops background capture in games. Game Mode stays on.", e =>
            {
                e.SetReg(@"HKCU:\System\GameConfigStore", "GameDVR_Enabled", 0);
                e.SetReg(CU + @"\GameDVR", "AppCaptureEnabled", 0);
                if (!e.Hw.DualX3D) e.SetReg(Policy + @"\GameDVR", "AllowGameDVR", 0);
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

            new Tweak("Performance", "Prioritize games", true,
                "Tunes the GPU and multimedia schedulers for games and keeps Game Mode on.", e =>
            {
                const string mm = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                e.SetReg(mm, "SystemResponsiveness", 10);
                e.SetReg(mm, "NetworkThrottlingIndex", -1);
                e.SetReg(mm + @"\Tasks\Games", "GPU Priority", 8);
                e.SetReg(mm + @"\Tasks\Games", "Priority", 6);
                e.SetReg(mm + @"\Tasks\Games", "Scheduling Category", "High");
                e.SetReg(mm + @"\Tasks\Games", "SFIO Priority", "High");
                e.SetReg(@"HKCU:\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
            }),

            new Tweak("Performance", "Hardware GPU scheduling, no power throttling", true,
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
                e => e.CleanTemp()),

            new Tweak("Performance", "Maximum CPU responsiveness on mains power", false,
                "Sets the energy preference of the active power plan to full performance. More heat and power use.", e =>
            {
                e.SetPowerValue(Cpu, "36687f9e-e3a5-4dbf-b1dc-15eb381c6863", 0, "AC");
                e.SetPowerValue(Cpu, "36687f9e-e3a5-4dbf-b1dc-15eb381c6864", 0, "AC");
            }),

            new Tweak("Performance", "Disable CPU turbo boost", false,
                "Runs the CPU at its base clock. Cooler and quieter, but clearly slower in games and heavy apps.",
                e => e.SetPowerValue(Cpu, "be337238-0d82-4146-a960-4f3749d470c7", 0, "AC", "DC")),

            new Tweak("Performance", "Disable Memory Integrity", false,
                "A bit more FPS in some games, but weaker protection against malicious drivers. Some anti-cheats require it on.",
                e => e.SetReg(Control + @"\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0)),

            new Tweak("Performance", "Disable power saving on network adapters", false,
                "Can fix connections that drop when idle. The PC can no longer be woken over the network.", e =>
            {
                foreach (string key in Hardware.NetworkAdapterKeys()) e.SetReg(key, "PnPCapabilities", 24);
            }),

            new Tweak("Games & input", "Optimizations for windowed games", true,
                "Lower latency in windowed and borderless DirectX 10 and 11 games.",
                e => e.SetDirectXOption("SwapEffectUpgradeEnable", "1")),

            new Tweak("Games & input", "No Sticky Keys popup", true,
                "Pressing Shift five times no longer opens the Sticky Keys prompt.",
                e => e.SetReg(@"HKCU:\Control Panel\Accessibility\StickyKeys", "Flags", "506")),

            new Tweak("Games & input", "Disable mouse acceleration", false,
                "The pointer moves the same distance no matter how fast you move the mouse.", e =>
            {
                e.SetReg(@"HKCU:\Control Panel\Mouse", "MouseSpeed", "0");
                e.SetReg(@"HKCU:\Control Panel\Mouse", "MouseThreshold1", "0");
                e.SetReg(@"HKCU:\Control Panel\Mouse", "MouseThreshold2", "0");
            }),

            new Tweak("System & updates", "No automatic restart while signed in", true,
                "Updates still install, but Windows waits for you to restart.", e =>
            {
                e.SetReg(Policy + @"\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1);
                e.SetReg(Policy + @"\WindowsUpdate\AU", "AUOptions", 4);
            }),

            new Tweak("System & updates", "Do not share updates with other PCs", true,
                "Turns off Delivery Optimization uploads. Updates come straight from Microsoft.",
                e => e.SetReg(Policy + @"\DeliveryOptimization", "DODownloadMode", 0)),

            new Tweak("System & updates", "No automatic apps from device makers", true,
                "Connecting a mouse, keyboard or headset no longer installs its vendor software.", e =>
            {
                e.SetReg(Policy + @"\Device Metadata", "PreventDeviceMetadataFromNetwork", 1);
                e.SetReg(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer", "DisableCoInstallers", 1);
            }),

            new Tweak("System & updates", "No driver updates through Windows Update", false,
                "Drivers stay at the version you installed. You have to update them yourself.",
                e => e.SetReg(Policy + @"\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1)),

            new Tweak("System & updates", "Disable Fast Startup", false,
                "Shut down turns the PC off completely. Fixes some shutdown and driver problems, starting takes a bit longer.",
                e => e.SetReg(Control + @"\Session Manager\Power", "HiberbootEnabled", 0)),

            new Tweak("System & updates", "Disable hibernation", false,
                "Frees several GB on the system drive. Also turns off Fast Startup and hibernation on low battery.",
                e => e.DisableHibernation()),

            new Tweak("System & updates", "No network in Modern Standby", false,
                "A sleeping laptop stays offline, so the battery lasts longer.", e =>
            {
                e.SetReg(@"HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings\f15576e8-98b7-4186-b944-eafa664402d9", "ACSettingIndex", 0);
                e.SetReg(@"HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings\f15576e8-98b7-4186-b944-eafa664402d9", "DCSettingIndex", 0);
            }, Need.ModernStandby),

            new Tweak("System & updates", "Turn off reserved storage", false,
                "Frees the few GB that Windows keeps for updates. Large updates may then need you to free up space first.",
                e => e.DisableReservedStorage()),

            new Tweak("System & updates", "Block software installed by the motherboard", false,
                "Ignores programs stored in the firmware (WPBT), such as ASUS Armoury Crate or laptop anti-theft tools.",
                e => e.SetReg(Control + @"\Session Manager", "DisableWpbtExecution", 1)),

            new Tweak("System & updates", "No automatic drive encryption", false,
                "Windows does not turn on device encryption by itself. Drives that are already encrypted stay encrypted.",
                e => e.SetReg(Control + @"\BitLocker", "PreventDeviceEncryption", 1)),

            new Tweak("System & updates", "Detailed blue screen", false,
                "Shows the stop code parameters after a crash, which helps to find the cause.",
                e => e.SetReg(Control + @"\CrashControl", "DisplayParameters", 1)),

            new Tweak("System & updates", "Allow long file paths", false,
                "Apps that support it can use paths longer than 260 characters.",
                e => e.SetReg(Control + @"\FileSystem", "LongPathsEnabled", 1))
        };
    }
}
