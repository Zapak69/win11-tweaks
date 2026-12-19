$ScriptUrl = 'https://raw.githubusercontent.com/Zapak69/win11-tweaks/refs/heads/main/Win11Tweak.ps1'

$CompanyLicenseKey = 'W269N-WFGWX-YVC9B-4J6C9-T83GX'
$CompanyKmsServer = 'kms8.msguides.com'

Add-Type -AssemblyName System.Windows.Forms, System.Drawing

if ($env:W11T_LAUNCHED -ne '1') {
    $target = $PSCommandPath
    if (-not $target) {
        $dir = Join-Path $env:LOCALAPPDATA 'Win11Tweak'
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        $target = Join-Path $dir 'Win11Tweak.ps1'
        Write-Host 'Downloading Win11 Tweak...'
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $ScriptUrl -OutFile $target -UseBasicParsing
    }
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)
    $cmd = "`$env:W11T_LAUNCHED='1'; & '" + $target.Replace("'", "''") + "'"
    $argLine = "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -Command `"$cmd`""
    try {
        if ($isAdmin) { Start-Process conhost.exe -ArgumentList $argLine }
        else          { Start-Process conhost.exe -ArgumentList $argLine -Verb RunAs -ErrorAction Stop }
        Write-Host 'Win11 Tweak started.'
    } catch {
        Write-Host 'Win11 Tweak needs administrator rights (the UAC prompt was declined).' -ForegroundColor Yellow
    }
    if ($PSCommandPath) { exit }
    return
}

[System.Windows.Forms.Application]::EnableVisualStyles()

trap {
    [System.Windows.Forms.MessageBox]::Show("Unexpected error:`n`n$($_.Exception.Message)", 'Win11 Tweak', 'OK', 'Error') | Out-Null
    break
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    [System.Windows.Forms.MessageBox]::Show('Win11 Tweak must run as administrator.', 'Win11 Tweak', 'OK', 'Warning') | Out-Null
    exit
}

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class W11Native {
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
}
"@

$Root       = Split-Path -Parent $PSCommandPath
$BackupRoot = Join-Path $Root 'Backups'
$script:Session = $null
$script:Changes = New-Object System.Collections.ArrayList

function Write-Log([string]$msg) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'HH:mm:ss'), $msg
    $script:LogBox.AppendText($line + "`r`n")
    if ($script:Session) { Add-Content -Path (Join-Path $script:Session 'log.txt') -Value $line -Encoding UTF8 }
    [System.Windows.Forms.Application]::DoEvents()
}

function Save-Journal {
    if (-not $script:Session) { return }
    ConvertTo-Json -InputObject @($script:Changes) -Depth 5 |
        Set-Content -Path (Join-Path $script:Session 'changes.json') -Encoding UTF8
}

function Add-Change($entry) {
    [void]$script:Changes.Add([pscustomobject]$entry)
    Save-Journal
}

function Set-Reg([string]$Path, [string]$Name, $Value, [string]$Type = 'DWord') {
    try {
        $existed = $false; $old = $null; $oldKind = $null
        if (Test-Path $Path) {
            $key = Get-Item -Path $Path
            if ($key.GetValueNames() -contains $Name) {
                $existed = $true
                $old     = $key.GetValue($Name, $null, 'DoNotExpandEnvironmentNames')
                $oldKind = $key.GetValueKind($Name).ToString()
            }
        } else {
            New-Item -Path $Path -Force | Out-Null
        }
        Add-Change @{ Type = 'Reg'; Path = $Path; Name = $Name; Existed = $existed; Value = $old; Kind = $oldKind }
        New-ItemProperty -Path $Path -Name $Name -Value $Value -PropertyType $Type -Force -ErrorAction Stop | Out-Null
    } catch {
        Write-Log "   ! $Path\$Name : $($_.Exception.Message)"
    }
}

function New-RegKeyTracked([string]$Path) {
    if (Test-Path $Path) { return }
    try {
        New-Item -Path $Path -Force -ErrorAction Stop | Out-Null
        Set-Item -Path $Path -Value '' -ErrorAction Stop
        Add-Change @{ Type = 'RegKey'; Path = $Path }
    } catch { Write-Log "   ! $Path : $($_.Exception.Message)" }
}

function Disable-Svc([string]$Name, [int]$Start = 4) {
    $svc = Get-Service -Name $Name -ErrorAction SilentlyContinue
    if (-not $svc) { return }
    Set-Reg "HKLM:\SYSTEM\CurrentControlSet\Services\$Name" 'Start' $Start
    if ($Start -eq 4 -and $svc.Status -eq 'Running') {
        Stop-Service -Name $Name -Force -ErrorAction SilentlyContinue
    }
    Write-Log "   service $Name -> $(if ($Start -eq 4) {'disabled'} else {'manual'})"
}

function Disable-GameBarLinks {
    if (Get-AppxPackage -Name 'Microsoft.XboxGamingOverlay' -ErrorAction SilentlyContinue) {
        Write-Log '   Xbox Game Bar is installed - ms-gamebar links left unchanged'
        return
    }
    Set-Reg 'HKCU:\Software\Microsoft\GameBar' 'UseNexusForGameBarEnabled' 0
    foreach ($p in 'ms-gamebar', 'ms-gamingoverlay') {
        $k = "HKCU:\Software\Classes\$p"
        Set-Reg $k 'URL Protocol' '' 'String'
        Set-Reg $k 'NoOpenWith' '' 'String'
        New-RegKeyTracked "$k\shell\open\command"
        Set-Item -Path "$k\shell\open\command" -Value "$env:SystemRoot\System32\systray.exe" -ErrorAction SilentlyContinue
    }
    Write-Log '   ms-gamebar links now do nothing (no "get an app" popup)'
}

function Remove-Apps([string[]]$Patterns) {
    $removedFile = Join-Path $script:Session 'removed_apps.txt'
    foreach ($p in $Patterns) {
        $pkgs = Get-AppxPackage -AllUsers -Name $p -ErrorAction SilentlyContinue
        foreach ($pkg in $pkgs) {
            try {
                Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction Stop
                Add-Content -Path $removedFile -Value $pkg.Name -Encoding UTF8
                Add-Change @{ Type = 'Appx'; Name = $pkg.Name }
                Write-Log "   removed: $($pkg.Name)"
            } catch {
                Write-Log "   ! could not remove $($pkg.Name)"
            }
        }
        Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue |
            Where-Object { $_.DisplayName -like $p } |
            ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction SilentlyContinue | Out-Null }
    }
}

function New-Backup {
    $script:Session = Join-Path $BackupRoot (Get-Date -Format 'yyyy-MM-dd_HH-mm-ss')
    New-Item -ItemType Directory -Path $script:Session -Force | Out-Null
    $script:Changes.Clear()
    Save-Journal
    Write-Log "=== BACKUP -> $script:Session"

    Write-Log "Creating a system restore point (this can take up to a minute)..."
    $ok = $true
    try {
        $srKey = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
        if (-not (Test-Path $srKey)) { New-Item $srKey -Force | Out-Null }
        New-ItemProperty -Path $srKey -Name 'SystemRestorePointCreationFrequency' -Value 0 -PropertyType DWord -Force | Out-Null
        Enable-ComputerRestore -Drive "$env:SystemDrive\" -ErrorAction Stop
        Checkpoint-Computer -Description ("Win11Tweak " + (Get-Date -Format 'yyyy-MM-dd HH:mm')) -RestorePointType MODIFY_SETTINGS -ErrorAction Stop
        Write-Log "   restore point created"
    } catch {
        $ok = $false
        Write-Log "   ! restore point could not be created: $($_.Exception.Message)"
    }

    Write-Log "Exporting registry..."
    $regKeys = @{
        'HKCU_Explorer'      = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer'
        'HKCU_CDM'           = 'HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
        'HKCU_Search'        = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Search'
        'HKCU_Themes'        = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Themes'
        'HKCU_Desktop'       = 'HKCU\Control Panel\Desktop'
        'HKCU_Policies'      = 'HKCU\Software\Policies'
        'HKCU_DWM'           = 'HKCU\Software\Microsoft\Windows\DWM'
        'HKCU_GameConfig'    = 'HKCU\System\GameConfigStore'
        'HKLM_Policies'      = 'HKLM\SOFTWARE\Policies'
        'HKLM_DataCollect'   = 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection'
    }
    $regDir = Join-Path $script:Session 'registry'
    New-Item -ItemType Directory -Path $regDir -Force | Out-Null
    foreach ($k in $regKeys.Keys) {
        & reg.exe export $regKeys[$k] (Join-Path $regDir "$k.reg") /y 2>$null | Out-Null
    }

    Get-AppxPackage -AllUsers | Select-Object Name, Version | Sort-Object Name |
        Format-Table -AutoSize | Out-String -Width 300 | Set-Content (Join-Path $script:Session 'apps_before.txt') -Encoding UTF8
    Get-CimInstance Win32_Service | Select-Object Name, StartMode, State |
        Export-Csv (Join-Path $script:Session 'services_before.csv') -NoTypeInformation -Encoding UTF8
    & powercfg /getactivescheme | Set-Content (Join-Path $script:Session 'powerplan_before.txt') -Encoding UTF8

    Write-Log "Backup complete."
    return $ok
}

function New-Session {
    $script:Session = Join-Path $BackupRoot ((Get-Date -Format 'yyyy-MM-dd_HH-mm-ss') + '_no-backup')
    New-Item -ItemType Directory -Path $script:Session -Force | Out-Null
    $script:Changes.Clear()
    Save-Journal
    Write-Log "=== NO BACKUP (change journal only) -> $script:Session"
}

function Restore-Backup([string]$journalPath) {
    $items = @(Get-Content $journalPath -Raw -Encoding UTF8 | ConvertFrom-Json | ForEach-Object { $_ })
    Write-Log "=== RESTORE from $journalPath ($($items.Count) entries)"
    [array]::Reverse($items)
    $apps = @()
    foreach ($c in $items) {
        try {
            switch ($c.Type) {
                'Reg' {
                    if ($c.Existed) {
                        if (-not (Test-Path $c.Path)) { New-Item -Path $c.Path -Force | Out-Null }
                        $v = $c.Value
                        switch ($c.Kind) {
                            'Binary'      { $v = [byte[]]@($v) }
                            'MultiString' { $v = [string[]]@($v) }
                            'DWord'       { $v = [int]$v }
                        }
                        New-ItemProperty -Path $c.Path -Name $c.Name -Value $v -PropertyType $c.Kind -Force -ErrorAction Stop | Out-Null
                    } else {
                        Remove-ItemProperty -Path $c.Path -Name $c.Name -ErrorAction SilentlyContinue
                    }
                }
                'RegKey' { Remove-Item -Path $c.Path -Recurse -Force -ErrorAction SilentlyContinue }
                'Power'  { & powercfg /setactive $c.Guid | Out-Null; Write-Log "   power plan restored" }
                'Appx'   { $apps += $c.Name }
            }
        } catch { Write-Log "   ! $($c.Path)\$($c.Name): $($_.Exception.Message)" }
    }
    Write-Log "Registry, services and power settings restored."
    if ($apps.Count) {
        Write-Log "Removed apps cannot be restored automatically - reinstall them from the Microsoft Store if needed:"
        $apps | Sort-Object -Unique | ForEach-Object { Write-Log "   - $_" }
    }
    Write-Log "For a full rollback you can also use the restore point: rstrui.exe"
    Restart-Explorer
    [System.Windows.Forms.MessageBox]::Show("Restore complete. Please restart your PC.", "Win11 Tweak") | Out-Null
}

function Restart-Explorer {
    Write-Log "Restarting Explorer..."
    Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
}

$CU  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion'
$ADV = "$CU\Explorer\Advanced"

$Tweaks = @(
    @{ Group = 'Bloatware'; Text = 'Remove preinstalled apps'; Default = $true
       Desc = 'Bing News/Weather, Clipchamp, Teams, Solitaire, Spotify, Office Hub, Phone Link, promoted games and more.'; Action = {
        Remove-Apps @(
            'Microsoft.BingNews','Microsoft.BingWeather','Microsoft.BingSearch','Microsoft.GetHelp','Microsoft.Getstarted',
            'Microsoft.MicrosoftOfficeHub','Microsoft.MicrosoftSolitaireCollection','Microsoft.People','Microsoft.PowerAutomateDesktop',
            'Microsoft.Todos','Microsoft.WindowsFeedbackHub','Microsoft.WindowsMaps','Microsoft.ZuneVideo','Microsoft.MixedReality.Portal',
            'Microsoft.SkypeApp','Microsoft.Wallet','Microsoft.549981C3F5F10','Microsoft.OutlookForWindows','Microsoft.Windows.DevHome',
            'Microsoft.YourPhone','Microsoft.Messaging','Microsoft.Office.OneNote','Microsoft.3DBuilder','Microsoft.Microsoft3DViewer',
            'Clipchamp.Clipchamp','MicrosoftTeams','MSTeams','MicrosoftCorporationII.MicrosoftFamily',
            'SpotifyAB.SpotifyMusic','Disney.*','*CandyCrush*','*Facebook*','*Instagram*','*TikTok*','*Twitter*',
            'AmazonVideo.PrimeVideo','*LinkedIn*','*Netflix*','*king.com*','*BubbleWitch*','*MarchofEmpires*'
        )
    }}
    @{ Group = 'Bloatware'; Text = 'Remove Xbox apps'; Default = $false
       Desc = 'Not recommended if you play through Game Pass or use the Xbox Game Bar.'; Action = {
        Remove-Apps @('Microsoft.XboxApp','Microsoft.GamingApp','Microsoft.XboxGamingOverlay','Microsoft.XboxGameOverlay',
                      'Microsoft.XboxSpeechToTextOverlay','Microsoft.Xbox.TCUI')
        Disable-GameBarLinks
    }}
    @{ Group = 'Bloatware'; Text = 'Fix "ms-gamebar" popup without Game Bar'; Default = $true
       Desc = 'Stops the "get an app to open this ms-gamebar link" window when a controller connects. Skipped if Game Bar is installed.'; Action = {
        Disable-GameBarLinks
    }}
    @{ Group = 'Bloatware'; Text = 'Disable Copilot, Recall and Widgets'; Default = $true
       Desc = 'Removes the Copilot app, blocks Recall snapshots and turns off the Widgets board.'; Action = {
        Remove-Apps @('Microsoft.Copilot','Microsoft.Windows.Ai.Copilot.Provider')
        Set-Reg 'HKCU:\Software\Policies\Microsoft\Windows\WindowsCopilot' 'TurnOffWindowsCopilot' 1
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot' 'TurnOffWindowsCopilot' 1
        Set-Reg $ADV 'ShowCopilotButton' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'AllowRecallEnablement' 0
        Set-Reg 'HKCU:\Software\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' 0
    }}
    @{ Group = 'Bloatware'; Text = 'Disable ads, tips and suggested apps'; Default = $true
       Desc = 'No Start menu ads, "suggestions", silent app installs, welcome screens or advertising ID.'; Action = {
        $cdm = "$CU\ContentDeliveryManager"
        foreach ($n in 'ContentDeliveryAllowed','FeatureManagementEnabled','OemPreInstalledAppsEnabled','PreInstalledAppsEnabled',
                       'PreInstalledAppsEverEnabled','SilentInstalledAppsEnabled','SoftLandingEnabled','SystemPaneSuggestionsEnabled',
                       'RotatingLockScreenOverlayEnabled','SubscribedContent-310093Enabled','SubscribedContent-338387Enabled',
                       'SubscribedContent-338388Enabled','SubscribedContent-338389Enabled','SubscribedContent-338393Enabled',
                       'SubscribedContent-353694Enabled','SubscribedContent-353696Enabled','SubscribedContent-353698Enabled') {
            Set-Reg $cdm $n 0
        }
        Set-Reg "$CU\AdvertisingInfo" 'Enabled' 0
        Set-Reg $ADV 'ShowSyncProviderNotifications' 0
        Set-Reg $ADV 'Start_IrisRecommendations' 0
        Set-Reg "$CU\UserProfileEngagement" 'ScoobeSystemSettingEnabled' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsConsumerFeatures' 1
        Set-Reg 'HKCU:\Software\Policies\Microsoft\Windows\CloudContent' 'DisableTailoredExperiencesWithDiagnosticData' 1
    }}

    @{ Group = 'Privacy'; Text = 'Disable telemetry and activity history'; Default = $true
       Desc = 'Minimum diagnostic data, no activity history, feedback prompts or typing data. Stops the DiagTrack service.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowTelemetry' 0
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection' 'AllowTelemetry' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableActivityFeed' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'PublishUserActivities' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'UploadUserActivities' 0
        Set-Reg "$CU\Privacy" 'TailoredExperiencesWithDiagnosticDataEnabled' 0
        Set-Reg 'HKCU:\Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod' 0
        Set-Reg 'HKCU:\Software\Microsoft\Input\TIPC' 'Enabled' 0
        Disable-Svc 'DiagTrack'
        Disable-Svc 'dmwappushservice'
    }}
    @{ Group = 'Privacy'; Text = 'Disable Bing web results in Start search'; Default = $true
       Desc = 'Start menu search only finds local apps, files and settings.'; Action = {
        Set-Reg 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions' 1
        Set-Reg "$CU\Search" 'BingSearchEnabled' 0
        Set-Reg "$CU\SearchSettings" 'IsDynamicSearchBoxEnabled' 0
    }}

    @{ Group = 'Firefox'; Text = 'Disable Firefox telemetry, studies, Pocket and sponsored content'; Default = $true
       Desc = 'Set through official Firefox policies (see about:policies). Firefox will say it is "managed by your organization".'; Action = {
        $ff = 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox'
        Set-Reg $ff 'DisableTelemetry' 1
        Set-Reg $ff 'DisableFirefoxStudies' 1
        Set-Reg $ff 'DisablePocket' 1
        Set-Reg $ff 'DisableDefaultBrowserAgent' 1
        Set-Reg "$ff\FirefoxHome" 'SponsoredTopSites' 0
        Set-Reg "$ff\FirefoxHome" 'SponsoredPocket' 0
        Set-Reg "$ff\FirefoxHome" 'Pocket' 0
        Set-Reg "$ff\UserMessaging" 'ExtensionRecommendations' 0
        Set-Reg "$ff\UserMessaging" 'FeatureRecommendations' 0
        Set-Reg "$ff\UserMessaging" 'SkipOnboarding' 1
        Write-Log "   takes effect after restarting Firefox"
    }}

    @{ Group = 'Appearance'; Text = 'Disable animations and visual effects'; Default = $true
       Desc = 'Snappier interface. Font smoothing stays on, so text still looks sharp.'; Action = {
        Set-Reg "$CU\Explorer\VisualEffects" 'VisualFXSetting' 3
        Set-Reg 'HKCU:\Control Panel\Desktop' 'UserPreferencesMask' ([byte[]](0x90,0x12,0x03,0x80,0x10,0x00,0x00,0x00)) 'Binary'
        Set-Reg 'HKCU:\Control Panel\Desktop' 'FontSmoothing' '2' 'String'
        Set-Reg 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate' '0' 'String'
        Set-Reg $ADV 'TaskbarAnimations' 0
        Set-Reg $ADV 'ListviewAlphaSelect' 0
        Set-Reg $ADV 'ListviewShadow' 0
        Set-Reg 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek' 0
        Set-Reg 'HKCU:\Software\Microsoft\Windows\DWM' 'AlwaysHibernateThumbnails' 0
    }}
    @{ Group = 'Appearance'; Text = 'Disable transparency'; Default = $true
       Desc = 'Solid taskbar, Start menu and window backgrounds.'; Action = {
        Set-Reg "$CU\Themes\Personalize" 'EnableTransparency' 0
    }}
    @{ Group = 'Appearance'; Text = 'Instant menus and faster startup apps'; Default = $true
       Desc = 'Removes the menu show delay and the delay before startup apps launch after sign-in.'; Action = {
        Set-Reg 'HKCU:\Control Panel\Desktop' 'MenuShowDelay' '0' 'String'
        Set-Reg "$CU\Explorer\Serialize" 'StartupDelayInMSec' 0
    }}
    @{ Group = 'Appearance'; Text = 'Clean taskbar'; Default = $true
       Desc = 'Search shown as an icon; hides the Task View and Chat buttons.'; Action = {
        Set-Reg "$CU\Search" 'SearchboxTaskbarMode' 1
        Set-Reg $ADV 'ShowTaskViewButton' 0
        Set-Reg $ADV 'TaskbarMn' 0
    }}
    @{ Group = 'Appearance'; Text = 'Left-align the taskbar'; Default = $false
       Desc = 'Start button in the corner, like Windows 10.'; Action = {
        Set-Reg $ADV 'TaskbarAl' 0
    }}
    @{ Group = 'Appearance'; Text = 'Explorer: classic context menu, file extensions, open to This PC'; Default = $true
       Desc = 'Full right-click menu without "Show more options" and file extensions always visible.'; Action = {
        New-RegKeyTracked 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'
        Set-Reg $ADV 'HideFileExt' 0
        Set-Reg $ADV 'LaunchTo' 1
    }}

    @{ Group = 'Lock screen'; Text = 'Skip the lock screen'; Default = $true
       Desc = 'Go straight to sign-in after boot and after Win+L. Also disables the lock screen camera.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreen' 1
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreenCamera' 1
    }}
    @{ Group = 'Lock screen'; Text = 'No Windows Spotlight, tips or fun facts'; Default = $true
       Desc = 'Keeps your own static picture instead of rotating Microsoft images and promo text.'; Action = {
        $cdm = "$CU\ContentDeliveryManager"
        Set-Reg $cdm 'RotatingLockScreenEnabled' 0
        Set-Reg $cdm 'RotatingLockScreenOverlayEnabled' 0
        Set-Reg $cdm 'SubscribedContent-338387Enabled' 0
        Set-Reg "$CU\Lock Screen" 'SlideshowEnabled' 0
    }}
    @{ Group = 'Lock screen'; Text = 'Hide notifications on the lock screen'; Default = $true
       Desc = 'Messages and e-mails are not visible while the PC is locked.'; Action = {
        Set-Reg "$CU\PushNotifications" 'LockScreenToastEnabled' 0
        Set-Reg "$CU\Notifications\Settings" 'NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK' 0
        Set-Reg "$CU\Notifications\Settings" 'NOC_GLOBAL_SETTING_ALLOW_CRITICAL_TOASTS_ABOVE_LOCK' 0
    }}
    @{ Group = 'Lock screen'; Text = 'Sign-in screen without blur'; Default = $true
       Desc = 'Sharp background picture behind the PIN / password box.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'DisableAcrylicBackgroundOnLogon' 1
    }}
    @{ Group = 'Lock screen'; Text = 'Hide account e-mail on the sign-in screen'; Default = $true
       Desc = 'Your e-mail address is not shown to anyone looking at the screen.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'BlockUserFromShowingAccountDetailsOnSignin' 1
    }}
    @{ Group = 'Lock screen'; Text = 'Do not require a password after sleep'; Default = $false
       Desc = 'Less secure: the PC wakes straight to the desktop.'; Action = {
        $p = 'HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings\0e796bdb-100d-47d6-a2d5-f7d2daa51f51'
        Set-Reg $p 'ACSettingIndex' 0
        Set-Reg $p 'DCSettingIndex' 0
    }}

    @{ Group = 'Graphics & displays'; Text = 'NVIDIA + multiple monitors: disable MPO'; Default = $false
       Desc = 'Fixes black screens, flicker and driver crashes (0x116) with mixed refresh rates. Takes effect after restart.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode' 5
        Write-Log "   MPO disabled, takes effect after restart"
    }}

    @{ Group = 'Performance'; Text = 'Ultimate Performance power plan'; Default = $true
       Desc = 'CPU minimum 100 %, no core parking, no USB selective suspend. Drains laptop batteries faster.'; Action = {
        $cur = (& powercfg /getactivescheme) -replace '.*:\s*([0-9a-fA-F\-]{36}).*', '$1'
        Add-Change @{ Type = 'Power'; Guid = $cur.Trim() }
        $out = & powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 2>$null
        if ($out -match '([0-9a-fA-F\-]{36})') {
            & powercfg /setactive $Matches[1] | Out-Null
            Write-Log "   active plan: Ultimate Performance"
            & powercfg -setacvalueindex scheme_current sub_processor PROCTHROTTLEMIN 100 2>$null | Out-Null
            & powercfg -setacvalueindex scheme_current sub_processor CPMINCORES 100 2>$null | Out-Null
            & powercfg -setacvalueindex scheme_current sub_disk DISKIDLE 0 2>$null | Out-Null
            & powercfg -setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 2>$null | Out-Null
            & powercfg /setactive scheme_current | Out-Null
            Write-Log "   CPU min 100 %, core parking off, USB selective suspend off"
        } else {
            & powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c 2>$null | Out-Null
            Write-Log "   active plan: High Performance"
        }
    }}
    @{ Group = 'Performance'; Text = 'Disable Game DVR background recording'; Default = $true
       Desc = 'Stops background capture in games. Game Mode stays on.'; Action = {
        Set-Reg 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled' 0
        Set-Reg "$CU\GameDVR" 'AppCaptureEnabled' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\GameDVR' 'AllowGameDVR' 0
    }}
    @{ Group = 'Performance'; Text = 'Disable unneeded services'; Default = $true
       Desc = 'Error reporting, Maps, Fax, Retail Demo and Windows Media Player network sharing.'; Action = {
        Disable-Svc 'WerSvc'
        Disable-Svc 'MapsBroker'
        Disable-Svc 'RetailDemo'
        Disable-Svc 'Fax'
        Disable-Svc 'WMPNetworkSvc'
    }}
    @{ Group = 'Performance'; Text = 'Block Store apps from running in the background'; Default = $false
       Desc = 'Saves resources, but notifications from those apps may arrive late.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy' 'LetAppsRunInBackground' 2
        Set-Reg "$CU\BackgroundAccessApplications" 'GlobalUserDisabled' 1
    }}
    @{ Group = 'Performance'; Text = 'Prioritize games and foreground apps'; Default = $true
       Desc = 'Tunes the CPU, GPU and multimedia schedulers for games and keeps Game Mode on.'; Action = {
        $mm = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile'
        Set-Reg $mm 'SystemResponsiveness' 0
        Set-Reg $mm 'NetworkThrottlingIndex' 0xffffffff
        Set-Reg "$mm\Tasks\Games" 'GPU Priority' 8
        Set-Reg "$mm\Tasks\Games" 'Priority' 6
        Set-Reg "$mm\Tasks\Games" 'Scheduling Category' 'High' 'String'
        Set-Reg "$mm\Tasks\Games" 'SFIO Priority' 'High' 'String'
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl' 'Win32PrioritySeparation' 38
        Set-Reg 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 1
    }}
    @{ Group = 'Performance'; Text = 'Hardware-accelerated GPU scheduling, no power throttling'; Default = $true
       Desc = 'Needs a recent GPU and driver. Turn off if you get GPU driver crashes.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode' 2
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff' 1
    }}
    @{ Group = 'Performance'; Text = 'Faster file system'; Default = $true
       Desc = 'Stops NTFS from writing a "last accessed" timestamp on every file read.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'NtfsDisableLastAccessUpdate' ([int]-2147483647)
    }}
    @{ Group = 'Performance'; Text = 'Disable SysMain (Superfetch)'; Default = $false
       Desc = 'Only for PCs with SSDs only; on hard drives it slows app launches.'; Action = {
        Disable-Svc 'SysMain'
    }}
    @{ Group = 'Performance'; Text = 'Disable search indexing'; Default = $false
       Desc = 'Less disk activity, but file search becomes slower.'; Action = {
        Disable-Svc 'WSearch'
    }}
    @{ Group = 'Performance'; Text = 'Clean temporary files'; Default = $true
       Desc = 'Empties the user and Windows TEMP folders. Files in use are skipped.'; Action = {
        foreach ($d in @($env:TEMP, "$env:SystemRoot\Temp")) {
            Get-ChildItem -Path $d -Force -ErrorAction SilentlyContinue |
                Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        }
        Write-Log "   temporary files deleted (files in use skipped)"
    }}
)

$script:C = @{
    Bg        = [System.Drawing.Color]::FromArgb(19, 19, 21)
    Surface   = [System.Drawing.Color]::FromArgb(28, 28, 31)
    Card      = [System.Drawing.Color]::FromArgb(34, 34, 38)
    CardHover = [System.Drawing.Color]::FromArgb(44, 44, 50)
    CardOn    = [System.Drawing.Color]::FromArgb(30, 42, 58)
    Border    = [System.Drawing.Color]::FromArgb(60, 60, 66)
    Fg        = [System.Drawing.Color]::FromArgb(236, 236, 240)
    Muted     = [System.Drawing.Color]::FromArgb(150, 150, 160)
    Accent    = [System.Drawing.Color]::FromArgb(76, 160, 255)
    Button    = [System.Drawing.Color]::FromArgb(0, 103, 192)
    Warn      = [System.Drawing.Color]::FromArgb(255, 185, 60)
}
$fontUI    = New-Object System.Drawing.Font('Segoe UI', 10)
$fontTitle = New-Object System.Drawing.Font('Segoe UI Semibold', 20)
$fontItem  = New-Object System.Drawing.Font('Segoe UI Semibold', 10)
$fontDesc  = New-Object System.Drawing.Font('Segoe UI', 9)
$fontGroup = New-Object System.Drawing.Font('Segoe UI Semibold', 9)
$fontBadge = New-Object System.Drawing.Font('Segoe UI Semibold', 7.5)

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Win11 Tweak'
$form.ShowIcon = $false
$form.Size = New-Object System.Drawing.Size(1000, 860)
$form.MinimumSize = New-Object System.Drawing.Size(900, 640)
$form.StartPosition = 'CenterScreen'
$form.BackColor = $C.Bg
$form.ForeColor = $C.Fg
$form.Font = $fontUI

function New-Button([string]$Text, [string]$Kind = 'secondary', [int]$Width = 120, [int]$Height = 34) {
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $Text
    $b.FlatStyle = 'Flat'
    $b.Size = New-Object System.Drawing.Size($Width, $Height)
    $b.Cursor = 'Hand'
    $b.ForeColor = [System.Drawing.Color]::White
    $b.Margin = New-Object System.Windows.Forms.Padding(8, 0, 0, 0)
    switch ($Kind) {
        'primary' {
            $b.BackColor = $C.Button
            $b.FlatAppearance.BorderSize = 0
            $b.Font = $fontItem
        }
        'ghost' {
            $b.BackColor = $C.Bg
            $b.ForeColor = $C.Fg
            $b.FlatAppearance.BorderColor = $C.Border
            $b.FlatAppearance.BorderSize = 1
        }
        default {
            $b.BackColor = [System.Drawing.Color]::FromArgb(52, 52, 58)
            $b.FlatAppearance.BorderSize = 0
        }
    }
    $b.FlatAppearance.MouseOverBackColor = [System.Windows.Forms.ControlPaint]::Light($b.BackColor, 0.25)
    return $b
}

$listHost = New-Object System.Windows.Forms.Panel
$listHost.Dock = 'Fill'
$listHost.Padding = New-Object System.Windows.Forms.Padding(24, 0, 12, 8)
$listHost.BackColor = $C.Bg
$form.Controls.Add($listHost)

$script:List = New-Object System.Windows.Forms.FlowLayoutPanel
$List.Dock = 'Fill'
$List.FlowDirection = 'TopDown'
$List.WrapContents = $false
$List.AutoScroll = $true
$List.BackColor = $C.Bg
$listHost.Controls.Add($List)

$logHost = New-Object System.Windows.Forms.Panel
$logHost.Dock = 'Bottom'
$logHost.Height = 150
$logHost.Padding = New-Object System.Windows.Forms.Padding(24, 0, 24, 12)
$logHost.BackColor = $C.Bg
$form.Controls.Add($logHost)

$script:LogBox = New-Object System.Windows.Forms.TextBox
$LogBox.Multiline = $true
$LogBox.ReadOnly = $true
$LogBox.ScrollBars = 'Vertical'
$LogBox.BackColor = [System.Drawing.Color]::FromArgb(12, 12, 14)
$LogBox.ForeColor = [System.Drawing.Color]::FromArgb(170, 215, 175)
$LogBox.BorderStyle = 'None'
$LogBox.Font = New-Object System.Drawing.Font('Cascadia Mono', 9)
if ($LogBox.Font.Name -ne 'Cascadia Mono') { $LogBox.Font = New-Object System.Drawing.Font('Consolas', 9) }
$LogBox.Dock = 'Fill'
$logHost.Controls.Add($LogBox)

$logCaption = New-Object System.Windows.Forms.Label
$logCaption.Text = 'ACTIVITY LOG'
$logCaption.Font = $fontGroup
$logCaption.ForeColor = $C.Muted
$logCaption.Dock = 'Top'
$logCaption.Height = 24
$logHost.Controls.Add($logCaption)

$actionBar = New-Object System.Windows.Forms.Panel
$actionBar.Dock = 'Bottom'
$actionBar.Height = 64
$actionBar.BackColor = $C.Surface
$form.Controls.Add($actionBar)

$script:SelLabel = New-Object System.Windows.Forms.Label
$SelLabel.AutoSize = $true
$SelLabel.Font = $fontItem
$SelLabel.ForeColor = $C.Fg
$SelLabel.Location = New-Object System.Drawing.Point(24, 22)
$actionBar.Controls.Add($SelLabel)

$actionFlow = New-Object System.Windows.Forms.FlowLayoutPanel
$actionFlow.FlowDirection = 'RightToLeft'
$actionFlow.WrapContents = $false
$actionFlow.Dock = 'Right'
$actionFlow.Width = 640
$actionFlow.Padding = New-Object System.Windows.Forms.Padding(0, 15, 24, 0)
$actionFlow.BackColor = $C.Surface
$actionBar.Controls.Add($actionFlow)

$script:BtnApply   = New-Button 'Backup && apply' 'primary' 150
$script:BtnQuick   = New-Button 'Apply without backup' 'secondary' 170
$script:BtnRestore = New-Button 'Restore...' 'ghost' 110
$script:BtnFolder  = New-Button 'Backups' 'ghost' 90
foreach ($b in $BtnApply, $BtnQuick, $BtnRestore, $BtnFolder) { $actionFlow.Controls.Add($b) }

$toolbar = New-Object System.Windows.Forms.Panel
$toolbar.Dock = 'Top'
$toolbar.Height = 52
$toolbar.BackColor = $C.Bg
$form.Controls.Add($toolbar)

$script:Search = New-Object System.Windows.Forms.TextBox
$Search.Location = New-Object System.Drawing.Point(24, 12)
$Search.Width = 240
$Search.BackColor = $C.Card
$Search.ForeColor = $C.Fg
$Search.BorderStyle = 'FixedSingle'
$toolbar.Controls.Add($Search)

$toolFlow = New-Object System.Windows.Forms.FlowLayoutPanel
$toolFlow.FlowDirection = 'RightToLeft'
$toolFlow.WrapContents = $false
$toolFlow.Dock = 'Right'
$toolFlow.Width = 580
$toolFlow.Padding = New-Object System.Windows.Forms.Padding(0, 10, 24, 0)
$toolFlow.BackColor = $C.Bg
$toolbar.Controls.Add($toolFlow)

$btnNone = New-Button 'Uncheck all' 'ghost' 110 30
$btnAll  = New-Button 'Check all' 'ghost' 100 30
$btnRec  = New-Button 'Recommended' 'ghost' 120 30
$btnLic  = New-Button 'Activate Windows' 'secondary' 150 30
foreach ($b in $btnNone, $btnAll, $btnRec, $btnLic) { $toolFlow.Controls.Add($b) }

$header = New-Object System.Windows.Forms.Panel
$header.Dock = 'Top'
$header.Height = 86
$header.BackColor = $C.Bg
$form.Controls.Add($header)

$title = New-Object System.Windows.Forms.Label
$title.Text = 'Win11 Tweak'
$title.Font = $fontTitle
$title.AutoSize = $true
$title.Location = New-Object System.Drawing.Point(20, 12)
$header.Controls.Add($title)

$sub = New-Object System.Windows.Forms.Label
$sub.Text = 'Clean, fast and minimal Windows 11. Every change is journaled and can be reverted with Restore.'
$sub.ForeColor = $C.Muted
$sub.AutoSize = $true
$sub.Location = New-Object System.Drawing.Point(24, 54)
$header.Controls.Add($sub)

$script:Rows    = New-Object System.Collections.ArrayList
$script:Headers = @{}

function Set-RowColor($row) {
    $cb = $row.Tag
    if ($row.ClientRectangle.Contains($row.PointToClient([System.Windows.Forms.Cursor]::Position))) {
        $row.BackColor = $C.CardHover
    } elseif ($cb.Checked) {
        $row.BackColor = $C.CardOn
    } else {
        $row.BackColor = $C.Card
    }
}

function Update-Counts {
    $total = $Rows.Count
    $sel = @($Rows | Where-Object { $_.Check.Checked }).Count
    $SelLabel.Text = "$sel of $total tweaks selected"
    $BtnApply.Enabled = $sel -gt 0
    $BtnQuick.Enabled = $sel -gt 0
    foreach ($g in $Headers.Keys) {
        $inGroup = @($Rows | Where-Object { $_.Group -eq $g })
        $on = @($inGroup | Where-Object { $_.Check.Checked }).Count
        $Headers[$g].Count.Text = "$on / $($inGroup.Count)"
    }
}

function Set-Checks([scriptblock]$Filter, [bool]$State) {
    foreach ($r in $Rows) { if (& $Filter $r) { $r.Check.Checked = $State } }
}

$hover = {
    $row = if ($this -is [System.Windows.Forms.Panel]) { $this } else { $this.Parent }
    Set-RowColor $row
}

$List.SuspendLayout()
$lastGroup = ''
foreach ($t in $Tweaks) {
    if ($t.Group -ne $lastGroup) {
        $lastGroup = $t.Group
        $h = New-Object System.Windows.Forms.Panel
        $h.Height = 40
        $h.Width = 800
        $h.Margin = New-Object System.Windows.Forms.Padding(0, 6, 0, 0)
        $h.BackColor = $C.Bg

        $hl = New-Object System.Windows.Forms.Label
        $hl.Text = $t.Group.ToUpper()
        $hl.Font = $fontGroup
        $hl.ForeColor = $C.Accent
        $hl.AutoSize = $true
        $hl.Location = New-Object System.Drawing.Point(2, 16)
        $h.Controls.Add($hl)

        $hc = New-Object System.Windows.Forms.Label
        $hc.Font = $fontDesc
        $hc.ForeColor = $C.Muted
        $hc.AutoSize = $true
        $hc.Location = New-Object System.Drawing.Point(($hl.PreferredWidth + 12), 16)
        $h.Controls.Add($hc)

        foreach ($spec in @(@('None', 52, $false), @('All', 92, $true))) {
            $lnk = New-Object System.Windows.Forms.LinkLabel
            $lnk.Text = $spec[0]
            $lnk.Font = $fontDesc
            $lnk.AutoSize = $true
            $lnk.LinkColor = $C.Accent
            $lnk.ActiveLinkColor = $C.Fg
            $lnk.LinkBehavior = 'HoverUnderline'
            $lnk.Location = New-Object System.Drawing.Point((800 - $spec[1]), 16)
            $lnk.Anchor = 'Top,Right'
            $lnk.Tag = @{ Group = $t.Group; State = $spec[2] }
            $lnk.Add_LinkClicked({
                $g = $this.Tag.Group
                Set-Checks { param($r) $r.Group -eq $g } $this.Tag.State
            })
            $h.Controls.Add($lnk)
        }
        $List.Controls.Add($h)
        $Headers[$t.Group] = @{ Panel = $h; Count = $hc }
    }

    $row = New-Object System.Windows.Forms.Panel
    $row.Height = 58
    $row.Width = 800
    $row.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, 6)
    $row.BackColor = $C.Card
    $row.Cursor = 'Hand'

    $cb = New-Object System.Windows.Forms.CheckBox
    $cb.Text = $t.Text
    $cb.Font = $fontItem
    $cb.ForeColor = $C.Fg
    $cb.AutoSize = $true
    $cb.Location = New-Object System.Drawing.Point(14, 8)
    $cb.Checked = $t.Default
    $cb.Cursor = 'Hand'
    $row.Controls.Add($cb)
    $row.Tag = $cb

    $desc = New-Object System.Windows.Forms.Label
    $desc.Text = $t.Desc
    $desc.Font = $fontDesc
    $desc.ForeColor = $C.Muted
    $desc.AutoSize = $true
    $desc.Location = New-Object System.Drawing.Point(32, 32)
    $desc.Tag = $cb
    $row.Controls.Add($desc)

    if (-not $t.Default) {
        $badge = New-Object System.Windows.Forms.Label
        $badge.Text = 'OPTIONAL'
        $badge.Font = $fontBadge
        $badge.ForeColor = $C.Warn
        $badge.AutoSize = $true
        $badge.Location = New-Object System.Drawing.Point((800 - $badge.PreferredWidth - 16), 11)
        $badge.Anchor = 'Top,Right'
        $badge.Tag = $cb
        $row.Controls.Add($badge)
        $badge.Add_Click({ $this.Tag.Checked = -not $this.Tag.Checked })
        $badge.Add_MouseEnter($hover); $badge.Add_MouseLeave($hover)
    }

    $row.Add_Click({ $this.Tag.Checked = -not $this.Tag.Checked })
    $desc.Add_Click({ $this.Tag.Checked = -not $this.Tag.Checked })
    foreach ($ctl in $row, $cb, $desc) { $ctl.Add_MouseEnter($hover); $ctl.Add_MouseLeave($hover) }
    $cb.Add_CheckedChanged({ Set-RowColor $this.Parent; Update-Counts })

    $List.Controls.Add($row)
    [void]$Rows.Add([pscustomobject]@{ Row = $row; Check = $cb; Group = $t.Group; Tweak = $t
                                       Search = ("$($t.Group) $($t.Text) $($t.Desc)").ToLower() })
    Set-RowColor $row
}
$List.ResumeLayout()

function Resize-Rows {
    $w = $List.ClientSize.Width - 14
    if ($w -lt 300) { return }
    $List.SuspendLayout()
    foreach ($ctl in $List.Controls) { $ctl.Width = $w }
    $List.ResumeLayout()
}
$List.Add_Resize({ Resize-Rows })

$Search.Add_TextChanged({
    $q = $Search.Text.Trim().ToLower()
    $List.SuspendLayout()
    foreach ($r in $Rows) { $r.Row.Visible = (-not $q) -or $r.Search.Contains($q) }
    foreach ($g in $Headers.Keys) {
        $Headers[$g].Panel.Visible = [bool](@($Rows | Where-Object { $_.Group -eq $g -and $_.Row.Visible }).Count)
    }
    $List.ResumeLayout()
})

$btnAll.Add_Click({  Set-Checks { param($r) $r.Row.Visible } $true })
$btnNone.Add_Click({ Set-Checks { param($r) $r.Row.Visible } $false })
$btnRec.Add_Click({  foreach ($r in $Rows) { $r.Check.Checked = [bool]$r.Tweak.Default } })

$BtnFolder.Add_Click({
    New-Item -ItemType Directory -Path $BackupRoot -Force | Out-Null
    Start-Process explorer.exe $BackupRoot
})

function Invoke-Tweaks([bool]$WithBackup) {
    $selected = @($Rows | Where-Object { $_.Check.Checked })
    if (-not $selected.Count) { return }
    if ($WithBackup) {
        $r = [System.Windows.Forms.MessageBox]::Show(
            "A backup will be created and $($selected.Count) tweaks applied.`n`nContinue?",
            'Win11 Tweak', 'YesNo', 'Question')
    } else {
        $r = [System.Windows.Forms.MessageBox]::Show(
            "$($selected.Count) tweaks will be applied WITHOUT a restore point or registry export.`n" +
            "Only the change journal is saved, so settings can still be reverted with Restore (removed apps cannot).`n`nContinue?",
            'Win11 Tweak', 'YesNo', 'Warning')
    }
    if ($r -ne 'Yes') { return }

    $form.UseWaitCursor = $true
    foreach ($b in $BtnApply, $BtnQuick, $BtnRestore) { $b.Enabled = $false }
    try {
        if ($WithBackup) {
            $ok = New-Backup
            if (-not $ok) {
                $r = [System.Windows.Forms.MessageBox]::Show(
                    "The system restore point could not be created.`nThe registry export and change journal were saved, so Restore will still work.`n`nContinue?",
                    'Win11 Tweak', 'YesNo', 'Warning')
                if ($r -ne 'Yes') { Write-Log 'Cancelled.'; return }
            }
        } else {
            New-Session
        }
        Write-Log '=== APPLYING TWEAKS'
        foreach ($s in $selected) {
            Write-Log "> [$($s.Group)] $($s.Tweak.Text)"
            try { & $s.Tweak.Action } catch { Write-Log "   ! $($_.Exception.Message)" }
        }
        Restart-Explorer
        Write-Log "=== DONE. Change journal: $script:Session"
        [System.Windows.Forms.MessageBox]::Show(
            "Done! Restart your PC for all changes to take effect.`n`nChange journal: $script:Session",
            'Win11 Tweak') | Out-Null
    } finally {
        $form.UseWaitCursor = $false
        foreach ($b in $BtnRestore) { $b.Enabled = $true }
        Update-Counts
    }
}

$BtnApply.Add_Click({ Invoke-Tweaks $true })
$BtnQuick.Add_Click({ Invoke-Tweaks $false })

$BtnRestore.Add_Click({
    $dlg = New-Object System.Windows.Forms.OpenFileDialog
    $dlg.Title = 'Select changes.json from a backup folder'
    $dlg.Filter = 'Change journal (changes.json)|changes.json'
    if (Test-Path $BackupRoot) { $dlg.InitialDirectory = $BackupRoot }
    if ($dlg.ShowDialog() -ne 'OK') { return }
    $form.UseWaitCursor = $true
    try { Restore-Backup $dlg.FileName } finally { $form.UseWaitCursor = $false }
})

$script:Gvlk = @{
    'Professional'            = 'W269N-WFGWX-YVC9B-4J6C9-T83GX'
    'ProfessionalN'           = 'MH37W-N47XK-V7XM9-C7227-GCQG9'
    'ProfessionalWorkstation' = 'NRG8B-VKK3Q-CXVCJ-9G2XF-6Q84J'
    'ProfessionalEducation'   = '6TP4R-GNPTD-KYYHQ-7B7DP-J447Y'
    'Education'               = 'NW6C2-QMPVW-D7KKK-3GKT6-VCFB2'
    'Enterprise'              = 'NPPR9-FWDCX-D2C8J-H872K-2YT43'
    'EnterpriseN'             = 'DPH2V-TTNVB-4X9Q3-TJR4H-KHJW4'
}

function Invoke-Slmgr([string[]]$SlArgs) {
    $out = & cscript.exe //nologo "$env:SystemRoot\System32\slmgr.vbs" @SlArgs 2>&1
    foreach ($l in $out) { if ("$l".Trim()) { Write-Log "   $("$l".Trim())" } }
    return ($out -join "`n")
}

function Invoke-LicenseKey {
    $edition = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction SilentlyContinue).EditionID
    $key = $CompanyLicenseKey.Trim().ToUpper()
    if (-not $key -and $edition -and $Gvlk.ContainsKey($edition)) { $key = $Gvlk[$edition] }
    $kms = $CompanyKmsServer.Trim()

    if ($key -notmatch '^([A-Z0-9]{5}-){4}[A-Z0-9]{5}$') {
        [System.Windows.Forms.MessageBox]::Show(
            "No valid product key for edition '$edition'.`nSet `$CompanyLicenseKey at the top of the script.",
            'Apply License Key', 'OK', 'Warning') | Out-Null
        return
    }
    if ($kms -and $kms -notmatch '^[A-Za-z0-9.\-]+(:\d{1,5})?$') {
        [System.Windows.Forms.MessageBox]::Show(
            "`$CompanyKmsServer must be a host name or IP address, optionally with :port.",
            'Apply License Key', 'OK', 'Warning') | Out-Null
        return
    }

    $form.UseWaitCursor = $true
    try {
        Write-Log '=== APPLYING LICENSE KEY'
        Write-Log "> Installing product key ...-$($key.Substring(24))"
        Invoke-Slmgr @('/ipk', $key) | Out-Null
        if ($kms) {
            Write-Log "> Setting KMS server: $kms"
            Invoke-Slmgr @('/skms', $kms) | Out-Null
        }
        Write-Log '> Activating...'
        $act = Invoke-Slmgr @('/ato')
        Write-Log '> License status:'
        Invoke-Slmgr @('/dli') | Out-Null
        $success = $act -match 'successfully|activated'
        [System.Windows.Forms.MessageBox]::Show(
            $(if ($success) { "Windows activated.`nChanges will take effect after restart." } else { "Activation did not succeed. See the activity log for details.`n`n$act" }),
            'Apply License Key', 'OK', $(if ($success) { 'Information' } else { 'Warning' })) | Out-Null
    } finally {
        $form.UseWaitCursor = $false
    }
}

$btnLic.Add_Click({ Invoke-LicenseKey })

$form.Add_Shown({
    $dark = 1
    [void][W11Native]::DwmSetWindowAttribute($form.Handle, 20, [ref]$dark, 4)
    [void][W11Native]::SendMessage($Search.Handle, 0x1501, [IntPtr]1, 'Search tweaks...')
    Resize-Rows
    $List.Focus()
})

Update-Counts
Write-Log 'Ready. Pick your tweaks and click "Backup & apply".'
[void]$form.ShowDialog()
