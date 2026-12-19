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
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool SetProcessPreferredUILanguages(uint flags, string languages, out uint count);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool GetPwrCapabilities([Out] byte[] capabilities);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
    public static Guid ActivePlan() {
        IntPtr p;
        if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return Guid.Empty;
        try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { LocalFree(p); }
    }
    public static bool ActivatePlan(Guid plan) { return PowerSetActiveScheme(IntPtr.Zero, ref plan) == 0; }
    public static long ReadPower(Guid plan, Guid sub, Guid setting, bool ac) {
        uint value;
        uint result = ac ? PowerReadACValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, out value)
                         : PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, out value);
        return result == 0 ? value : -1L;
    }
    public static bool WritePower(Guid plan, Guid sub, Guid setting, bool ac, uint value) {
        return (ac ? PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, value)
                   : PowerWriteDCValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, value)) == 0;
    }
    public static bool ModernStandby() {
        byte[] capabilities = new byte[256];
        return GetPwrCapabilities(capabilities) && capabilities[20] != 0;
    }
}
"@

$languages = [uint32]0
[void][W11Native]::SetProcessPreferredUILanguages(8, "en-US`0", [ref]$languages)
[Threading.Thread]::CurrentThread.CurrentUICulture = 'en-US'

function Get-ErrorText($ErrorRecord) {
    $message = $ErrorRecord.Exception.Message
    if ($message -match '[\u00C0-\u1FFF\u2070-\uFFFF]') {
        $cause = $ErrorRecord.Exception.GetBaseException()
        return 'Windows error 0x{0:X8}' -f $(if ($cause -is [ComponentModel.Win32Exception]) { $cause.NativeErrorCode } else { $cause.HResult })
    }
    return $message.Trim()
}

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
        Write-Log "   ! $Path\$Name : $(Get-ErrorText $_)"
    }
}

function New-RegKeyTracked([string]$Path) {
    if (Test-Path $Path) { return }
    try {
        New-Item -Path $Path -Force -ErrorAction Stop | Out-Null
        Set-Item -Path $Path -Value '' -ErrorAction Stop
        Add-Change @{ Type = 'RegKey'; Path = $Path }
    } catch { Write-Log "   ! $Path : $(Get-ErrorText $_)" }
}

function Set-Svc([string]$Name, [int]$Start) {
    $svc = Get-Service -Name $Name -ErrorAction SilentlyContinue
    if (-not $svc) { return }
    Set-Reg "HKLM:\SYSTEM\CurrentControlSet\Services\$Name" 'Start' $Start
    if ($Start -eq 4 -and $svc.Status -eq 'Running') {
        Stop-Service -Name $Name -Force -ErrorAction SilentlyContinue
    }
    Write-Log "   service $Name -> $(if ($Start -eq 4) {'disabled'} elseif ($Start -eq 3) {'manual'} else {'automatic'})"
}

function Disable-Svc([string]$Name) { Set-Svc $Name 4 }

function Get-RegText([string]$Path, [string]$Name) {
    $key = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    if (-not $key) { return '' }
    return "$($key.GetValue($Name, ''))".Trim()
}

$ClassRoot = 'HKLM:\SYSTEM\CurrentControlSet\Control\Class'

function Get-ClassKeys([string]$Class) {
    Get-ChildItem -LiteralPath "$ClassRoot\$Class" -ErrorAction SilentlyContinue |
        Where-Object { $_.PSChildName -match '^\d+$' } | ForEach-Object { "$ClassRoot\$Class\$($_.PSChildName)" }
}

function Get-NetworkAdapterKeys {
    Get-ClassKeys '{4d36e972-e325-11ce-bfc1-08002be10318}' |
        Where-Object { (Get-RegText $_ 'DeviceInstanceID') -match '^(PCI|USB)\\' }
}

function New-Gpu([string]$DeviceId, [string]$Name, [string]$Key) {
    if ($DeviceId -notmatch '^PCI\\VEN_([0-9A-F]{4})') { return }
    $vendor = switch ($Matches[1]) { '1002' { 'AMD' } '10DE' { 'NVIDIA' } '8086' { 'Intel' } default { 'Other' } }
    [pscustomobject]@{ Vendor = $vendor; Name = $Name; Key = $Key }
}

function New-Hardware([string]$CpuVendor, [string]$CpuName, [object[]]$Gpus, [bool]$ModernStandby) {
    $vendors = @($Gpus | ForEach-Object { $_.Vendor })
    @{
        CpuName       = $CpuName
        Gpus          = $Gpus
        AmdGpu        = $vendors -contains 'AMD'
        Amd           = $CpuVendor -eq 'AuthenticAMD' -or $vendors -contains 'AMD'
        Intel         = $CpuVendor -eq 'GenuineIntel' -or $vendors -contains 'Intel'
        IntelArc      = [bool]@($Gpus | Where-Object { $_.Vendor -eq 'Intel' -and $_.Name -cmatch 'Arc\S*\s+(Pro\s+)?[AB]\d' }).Count
        DualX3D       = $CpuVendor -eq 'AuthenticAMD' -and $CpuName -cmatch '(7900|7950|9900|9950)X3D(?!2)|(7945|9955)HX3D'
        ModernStandby = $ModernStandby
    }
}

function Get-Hardware {
    $cpu = 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0'
    $gpus = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | ForEach-Object {
        $driver = Get-RegText "HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)" 'Driver'
        New-Gpu $_.PNPDeviceID $_.Name $(if ($driver) { "$ClassRoot\$driver" } else { '' })
    })
    if (-not $gpus.Count) {
        $gpus = @(Get-ClassKeys '{4d36e968-e325-11ce-bfc1-08002be10318}' | ForEach-Object {
            New-Gpu (Get-RegText $_ 'MatchingDeviceId') (Get-RegText $_ 'DriverDesc') $_
        })
    }
    New-Hardware (Get-RegText $cpu 'VendorIdentifier') (Get-RegText $cpu 'ProcessorNameString') $gpus ([W11Native]::ModernStandby())
}

function Get-MissingReason([string]$Need) {
    switch ($Need) {
        'Amd'           { if (-not $Hw.Amd) { 'AMD only' } }
        'AmdGpu'        { if (-not $Hw.AmdGpu) { 'AMD GPU only' } }
        'DualX3D'       { if (-not $Hw.DualX3D) { 'Dual-CCD Ryzen X3D only' } }
        'NotDualX3D'    { if ($Hw.DualX3D) { 'Not for dual-CCD Ryzen X3D' } }
        'Intel'         { if (-not $Hw.Intel) { 'Intel only' } }
        'IntelArc'      { if (-not $Hw.IntelArc) { 'Intel Arc card only' } }
        'ModernStandby' { if (-not $Hw.ModernStandby) { 'Modern Standby only' } }
    }
}

function Format-HardwareName([string]$Name) {
    (($Name -replace '^\d+th Gen |\((R|TM|C)\)|\sCPU\b|\s@.*$|\s\S+-Core Processor|\sw/.*$', ' ') -replace '\s+', ' ').Trim()
}

function Get-HardwareSummary {
    $cpu = if ($Hw.CpuName) { Format-HardwareName $Hw.CpuName } else { 'not detected' }
    $gpu = if ($Hw.Gpus.Count) { @($Hw.Gpus | ForEach-Object { Format-HardwareName $_.Name }) -join ' + ' } else { 'not detected' }
    "CPU: $cpu     GPU: $gpu"
}

$script:Hw = Get-Hardware

function Get-TrackingTask([string]$Path) {
    $scheduler = New-Object -ComObject Schedule.Service
    $scheduler.Connect()
    try { $scheduler.GetFolder('\').GetTask($Path) } catch { }
}

function Disable-TrackingTask([string]$Path) {
    $task = Get-TrackingTask $Path
    if (-not $task -or -not $task.Enabled) { return }
    Add-Change @{ Type = 'Task'; Path = $Path }
    $task.Enabled = $false
    Write-Log "   task $($task.Name) -> disabled"
}

function Set-PowerValue([string]$Sub, [string]$Setting, [int]$Value, [string[]]$Sources) {
    $plan = [W11Native]::ActivePlan()
    foreach ($source in $Sources) {
        $old = [W11Native]::ReadPower($plan, $Sub, $Setting, $source -eq 'AC')
        if ($old -lt 0) {
            Write-Log '   ! this power setting is not available on this PC'
            return
        }
        Add-Change @{ Type = 'PowerValue'; Guid = "$plan"; Path = "$Sub\$Setting"; Name = $source; Value = $old }
        if (-not [W11Native]::WritePower($plan, $Sub, $Setting, $source -eq 'AC', $Value)) {
            Write-Log '   ! the power setting could not be changed'
        }
    }
    [void][W11Native]::ActivatePlan($plan)
}

function Save-ActivePlan {
    $current = [W11Native]::ActivePlan()
    if ($current -eq [guid]::Empty) {
        Write-Log '   ! the active power plan could not be read, skipped'
        return $false
    }
    Add-Change @{ Type = 'Power'; Guid = "$current" }
    return $true
}

function Set-BalancedPlan {
    if (-not (Save-ActivePlan)) { return }
    if ([W11Native]::ActivatePlan('381b4222-f694-41f0-9685-ff5bb260df2e')) { Write-Log '   active plan: Balanced' }
    else { Write-Log '   ! the Balanced power plan was not found' }
}

function Set-UltimatePlan {
    if (-not (Save-ActivePlan)) { return }
    $own = '57313154-7765-4b61-8b2c-0f6e1d9a4c35'
    if (-not ((& powercfg /list) -match $own)) {
        & powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 $own 2>$null | Out-Null
    }
    if (-not [W11Native]::ActivatePlan($own)) {
        if ([W11Native]::ActivatePlan('8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c')) { Write-Log '   active plan: High Performance' }
        else { Write-Log '   ! no high performance plan is available on this PC' }
        return
    }
    Write-Log '   active plan: Ultimate Performance'
    & powercfg -setacvalueindex scheme_current sub_processor PROCTHROTTLEMIN 100 2>$null | Out-Null
    & powercfg -setacvalueindex scheme_current sub_processor CPMINCORES 100 2>$null | Out-Null
    & powercfg -setacvalueindex scheme_current sub_disk DISKIDLE 0 2>$null | Out-Null
    & powercfg -setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 2>$null | Out-Null
    & powercfg /setactive scheme_current | Out-Null
    Write-Log '   CPU min 100 %, core parking off, USB selective suspend off'
}

function Set-DirectXOption([string]$Name, [string]$Value) {
    $key = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
    $options = @((Get-RegText $key 'DirectXUserGlobalSettings') -split ';' | Where-Object { $_ -and $_ -notlike "$Name=*" })
    Set-Reg $key 'DirectXUserGlobalSettings' ((($options + "$Name=$Value") -join ';') + ';') 'String'
}

function Disable-Hibernation {
    if ((Get-RegText 'HKLM:\SYSTEM\CurrentControlSet\Control\Power' 'HibernateEnabled') -in '', '0') {
        Write-Log '   hibernation is already off'
        return
    }
    Add-Change @{ Type = 'Hibernate' }
    & powercfg /hibernate off | Out-Null
    Write-Log '   hibernation off'
}

function Disable-ReservedStorage {
    try {
        if ((Get-WindowsReservedStorageState -ErrorAction Stop | Out-String) -notmatch 'Enabled') {
            Write-Log '   reserved storage is already off'
            return
        }
        Set-WindowsReservedStorageState -State Disabled -ErrorAction Stop | Out-Null
        Add-Change @{ Type = 'ReservedStorage' }
        Write-Log '   reserved storage off'
    } catch {
        Write-Log "   ! reserved storage could not be turned off: $(Get-ErrorText $_)"
    }
}

$OneDriveScript = {
$uninstall = 'Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe'
$entries = @("HKLM:\SOFTWARE\$uninstall", "HKLM:\SOFTWARE\WOW6432Node\$uninstall", "HKCU:\Software\$uninstall" | Where-Object { Test-Path $_ })
$folders = @(@($env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial) +
    @(Get-ChildItem 'HKCU:\Software\Microsoft\OneDrive\Accounts' -ErrorAction SilentlyContinue | ForEach-Object { $_.GetValue('UserFolder') }) |
    Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique)
foreach ($name in 'Desktop', 'MyDocuments', 'MyPictures', 'MyMusic', 'MyVideos') {
    $path = [Environment]::GetFolderPath($name)
    if (@($folders | Where-Object { $path.StartsWith("$_\", 'OrdinalIgnoreCase') }).Count) { "SKIP|$($name -replace '^My')"; return }
}
if ($entries.Count) {
    Stop-Process -Name OneDrive, FileCoAuth, OneDrive.Sync.Service -Force -ErrorAction SilentlyContinue
    $locked = @()
    try {
        foreach ($folder in $folders) {
            & icacls.exe $folder /deny '*S-1-5-32-544:(D,DC)' 2>$null | Out-Null
            if ($LASTEXITCODE -ne 0) { 'FAIL|the OneDrive folder could not be protected, nothing was removed'; return }
            $locked += $folder
        }
        foreach ($entry in $entries) {
            if ("$((Get-Item $entry).GetValue('UninstallString'))" -notmatch '^"?(.+?\.exe)"?\s*(.*)$') { continue }
            $setup = $Matches[1]
            $arguments = if ($Matches[2]) { $Matches[2] } else { '/uninstall' }
            $signature = Get-AuthenticodeSignature -LiteralPath $setup -ErrorAction SilentlyContinue
            if ("$($signature.Status)" -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation,') { continue }
            $process = Start-Process -FilePath $setup -ArgumentList $arguments -PassThru
            [void]$process.WaitForExit(300000)
        }
        for ($i = 0; $i -lt 30 -and @($entries | Where-Object { Test-Path $_ }).Count; $i++) { Start-Sleep -Seconds 1 }
    } finally {
        foreach ($folder in $locked) { & icacls.exe $folder /remove:d '*S-1-5-32-544' 2>$null | Out-Null }
    }
    if (@($entries | Where-Object { Test-Path $_ }).Count) { 'FAIL|the OneDrive uninstaller did not finish' } else { 'OK|' }
} else { 'NONE|' }
'HIDE|{018D5C66-4533-4307-9B53-224DE2ED1FE6}'
Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace' -ErrorAction SilentlyContinue |
    Where-Object { "$($_.GetValue(''))" -like 'OneDrive*' } | ForEach-Object { "HIDE|$($_.PSChildName)" }
}

function Uninstall-OneDrive {
    foreach ($line in @(& $OneDriveScript)) {
        $status, $value = "$line" -split '\|', 2
        switch ($status) {
            'SKIP' { Write-Log "   ! OneDrive backs up your $value folder. Turn that off in the OneDrive settings first, nothing was changed" }
            'FAIL' { Write-Log "   ! $value" }
            'NONE' { Write-Log '   OneDrive is not installed' }
            'OK'   {
                Add-Change @{ Type = 'Appx'; Name = 'Microsoft OneDrive (onedrive.com/download)' }
                Write-Log '   OneDrive uninstalled, files in its folder were kept'
            }
            'HIDE' { Set-Reg "HKCU:\Software\Classes\CLSID\$value" 'System.IsPinnedToNameSpaceTree' 0 }
        }
    }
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
        Write-Log "   ! restore point could not be created: $(Get-ErrorText $_)"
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
                'PowerValue' {
                    $sub, $setting = $c.Path -split '\\'
                    if (-not [W11Native]::WritePower($c.Guid, $sub, $setting, $c.Name -eq 'AC', $c.Value)) { throw 'the power plan no longer exists' }
                    if ([W11Native]::ActivePlan() -eq [guid]$c.Guid) { [void][W11Native]::ActivatePlan($c.Guid) }
                }
                'Task' {
                    if ($c.Path -notlike '\Microsoft\Windows\*') { throw 'unexpected task in the journal, left unchanged' }
                    $task = Get-TrackingTask $c.Path
                    if ($task) { $task.Enabled = $true }
                }
                'Hibernate'       { & powercfg /hibernate on | Out-Null; Write-Log '   hibernation on' }
                'ReservedStorage' { Set-WindowsReservedStorageState -State Enabled -ErrorAction Stop | Out-Null; Write-Log '   reserved storage on' }
                'Appx'   { $apps += $c.Name }
            }
        } catch { Write-Log "   ! $($c.Path)\$($c.Name): $(Get-ErrorText $_)" }
    }
    Write-Log "Registry, services, scheduled tasks and power settings restored."
    if ($apps.Count) {
        Write-Log "Removed apps cannot be restored automatically - reinstall them yourself if needed:"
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
$EDGE = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'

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
    @{ Group = 'Bloatware'; Text = 'Remove Xbox apps'; Default = $false; Needs = 'NotDualX3D'
       Desc = 'Not recommended if you play through Game Pass or use the Xbox Game Bar.'; Action = {
        Remove-Apps @('Microsoft.XboxApp','Microsoft.GamingApp','Microsoft.XboxGamingOverlay','Microsoft.XboxGameOverlay',
                      'Microsoft.XboxSpeechToTextOverlay','Microsoft.Xbox.TCUI')
        Disable-GameBarLinks
    }}
    @{ Group = 'Bloatware'; Text = 'Uninstall OneDrive'; Default = $false
       Desc = 'Removes the app and its entry in Explorer. Files in your OneDrive folder stay. Skipped if it backs up your Desktop or Documents.'; Action = {
        Uninstall-OneDrive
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
    @{ Group = 'Bloatware'; Text = 'No Microsoft 365 ads in Settings'; Default = $true
       Desc = 'Removes the Microsoft 365 and account offers from the Settings home page.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableConsumerAccountStateContent' 1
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
    @{ Group = 'Privacy'; Text = 'Disable speech, typing and app launch tracking'; Default = $true
       Desc = 'No online speech recognition (voice typing uses it), no inking and typing data, no list of most used apps.'; Action = {
        Set-Reg 'HKCU:\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy' 'HasAccepted' 0
        Set-Reg 'HKCU:\Software\Microsoft\InputPersonalization' 'RestrictImplicitInkCollection' 1
        Set-Reg 'HKCU:\Software\Microsoft\InputPersonalization' 'RestrictImplicitTextCollection' 1
        Set-Reg 'HKCU:\Software\Microsoft\InputPersonalization\TrainedDataStore' 'HarvestContacts' 0
        Set-Reg 'HKCU:\Software\Microsoft\Personalization\Settings' 'AcceptedPrivacyPolicy' 0
        Set-Reg $ADV 'Start_TrackProgs' 0
    }}
    @{ Group = 'Privacy'; Text = 'Disable telemetry scheduled tasks'; Default = $true
       Desc = 'Turns off the Customer Experience, Compatibility Appraiser, Feedback and Autochk data collection tasks.'; Action = {
        foreach ($n in 'Customer Experience Improvement Program\Consolidator',
                       'Customer Experience Improvement Program\UsbCeip',
                       'Application Experience\Microsoft Compatibility Appraiser',
                       'Application Experience\Microsoft Compatibility Appraiser Exp',
                       'Application Experience\ProgramDataUpdater',
                       'Feedback\Siuf\DmClient',
                       'Feedback\Siuf\DmClientOnScenarioDownload',
                       'Autochk\Proxy') {
            Disable-TrackingTask "\Microsoft\Windows\$n"
        }
    }}
    @{ Group = 'Privacy'; Text = 'Turn off location services'; Default = $false
       Desc = 'Apps and Windows cannot see your location. Maps, weather and automatic time zone stop using it.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors' 'DisableLocation' 1
    }}
    @{ Group = 'Privacy'; Text = 'Turn off Find My Device'; Default = $false
       Desc = 'The PC no longer reports its location to your Microsoft account. You cannot locate it if it gets lost.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\FindMyDevice' 'AllowFindMyDevice' 0
    }}

    @{ Group = 'Edge & AI'; Text = 'Disable Edge ads, news and shopping offers'; Default = $true
       Desc = 'No news feed, sponsored links, shopping assistant or rewards. Edge will say it is "managed by your organization".'; Action = {
        Set-Reg $EDGE 'NewTabPageContentEnabled' 0
        Set-Reg $EDGE 'NewTabPageHideDefaultTopSites' 1
        Set-Reg $EDGE 'EdgeShoppingAssistantEnabled' 0
        Set-Reg $EDGE 'TabServicesEnabled' 0
        Set-Reg $EDGE 'AlternateErrorPagesEnabled' 0
        Set-Reg $EDGE 'UserFeedbackAllowed' 0
        Set-Reg $EDGE 'ShowRecommendationsEnabled' 0
        Set-Reg $EDGE 'WalletDonationEnabled' 0
        Set-Reg $EDGE 'HideFirstRunExperience' 1
        Set-Reg $EDGE 'ShowMicrosoftRewards' 0
        Set-Reg $EDGE 'DefaultBrowserSettingEnabled' 0
        Set-Reg $EDGE 'DefaultBrowserSettingsCampaignEnabled' 0
        Set-Reg $EDGE 'SpotlightExperiencesAndRecommendationsEnabled' 0
        Set-Reg $EDGE 'ShowAcrobatSubscriptionButton' 0
    }}
    @{ Group = 'Edge & AI'; Text = 'Stop Edge from running in the background'; Default = $true
       Desc = 'No startup boost and no background processes after you close the browser.'; Action = {
        Set-Reg $EDGE 'StartupBoostEnabled' 0
        Set-Reg $EDGE 'BackgroundModeEnabled' 0
    }}
    @{ Group = 'Edge & AI'; Text = 'Disable Copilot and AI in Edge'; Default = $true
       Desc = 'Removes the sidebar with Copilot, page reading, AI history search, AI themes and writing help.'; Action = {
        Set-Reg $EDGE 'CopilotCDPPageContext' 0
        Set-Reg $EDGE 'CopilotPageContext' 0
        Set-Reg $EDGE 'HubsSidebarEnabled' 0
        Set-Reg $EDGE 'Microsoft365CopilotChatIconEnabled' 0
        Set-Reg $EDGE 'EdgeEntraCopilotPageContext' 0
        Set-Reg $EDGE 'EdgeHistoryAISearchEnabled' 0
        Set-Reg $EDGE 'ComposeInlineEnabled' 0
        Set-Reg $EDGE 'GenAILocalFoundationalModelSettings' 1
        Set-Reg $EDGE 'NewTabPageBingChatEnabled' 0
        Set-Reg $EDGE 'BuiltInAIAPIsEnabled' 0
        Set-Reg $EDGE 'AIGenThemesEnabled' 0
        Set-Reg $EDGE 'ShareBrowsingHistoryWithCopilotSearchAllowed' 0
    }}
    @{ Group = 'Edge & AI'; Text = 'Disable AI in Paint and Notepad'; Default = $false
       Desc = 'Removes Cocreator, generative fill and erase, background removal and the Notepad writing tools.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint' 'DisableCocreator' 1
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint' 'DisableGenerativeFill' 1
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint' 'DisableImageCreator' 1
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint' 'DisableGenerativeErase' 1
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint' 'DisableRemoveBackground' 1
        Set-Reg 'HKLM:\SOFTWARE\Policies\WindowsNotepad' 'DisableAIFeatures' 1
    }}
    @{ Group = 'Edge & AI'; Text = 'Start the Windows AI service only on demand'; Default = $true
       Desc = 'The AI Fabric service no longer starts with Windows. Apps that need it can still start it.'; Action = {
        Set-Svc 'WSAIFabricSvc' 3
    }}

    @{ Group = 'Firefox'; Text = 'Disable Firefox telemetry and sponsored content'; Default = $true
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
    @{ Group = 'Appearance'; Text = 'End task in the taskbar menu'; Default = $true
       Desc = 'Right-click a taskbar icon to close a frozen app without opening Task Manager.'; Action = {
        Set-Reg "$ADV\TaskbarDeveloperSettings" 'TaskbarEndTask' 1
    }}
    @{ Group = 'Appearance'; Text = 'Taskbar click opens the last active window'; Default = $false
       Desc = 'For apps with several windows. Click again to switch to the next one, hover to see them all.'; Action = {
        Set-Reg $ADV 'LastActiveClick' 1
    }}
    @{ Group = 'Appearance'; Text = 'Hide Recommended in the Start menu'; Default = $false
       Desc = 'Removes the section with recent files and suggestions. Some Windows builds ignore this setting.'; Action = {
        Set-Reg 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' 'HideRecommendedSection' 1
    }}
    @{ Group = 'Appearance'; Text = 'Hide Phone Link in the Start menu'; Default = $false
       Desc = 'Removes the phone panel next to the Start menu.'; Action = {
        Set-Reg "$CU\Start\Companions\Microsoft.YourPhone_8wekyb3d8bbwe" 'IsEnabled' 0
    }}
    @{ Group = 'Appearance'; Text = 'Dark mode'; Default = $false
       Desc = 'Dark theme for Windows and for apps that support it.'; Action = {
        Set-Reg "$CU\Themes\Personalize" 'AppsUseLightTheme' 0
        Set-Reg "$CU\Themes\Personalize" 'SystemUsesLightTheme' 0
    }}
    @{ Group = 'Appearance'; Text = 'Show seconds in the taskbar clock'; Default = $false
       Desc = 'The clock then updates every second, which uses slightly more power.'; Action = {
        Set-Reg $ADV 'ShowSecondsInSystemClock' 1
    }}

    @{ Group = 'File Explorer'; Text = 'Compact view'; Default = $true
       Desc = 'Less space between files and folders, so more of them fit on the screen. Same as View > Compact view.'; Action = {
        Set-Reg $ADV 'UseCompactMode' 1
    }}
    @{ Group = 'File Explorer'; Text = 'Show file name extensions'; Default = $true
       Desc = 'Always shows .exe, .pdf, .jpg and so on, which also makes disguised files easier to spot.'; Action = {
        Set-Reg $ADV 'HideFileExt' 0
    }}
    @{ Group = 'File Explorer'; Text = 'Show hidden files'; Default = $true
       Desc = 'Shows hidden files and folders. Protected system files stay hidden.'; Action = {
        Set-Reg $ADV 'Hidden' 1
    }}
    @{ Group = 'File Explorer'; Text = 'Open to This PC'; Default = $true
       Desc = 'New Explorer windows start with your drives instead of Home.'; Action = {
        Set-Reg $ADV 'LaunchTo' 1
    }}
    @{ Group = 'File Explorer'; Text = 'Classic context menu'; Default = $true
       Desc = 'Full right-click menu without "Show more options".'; Action = {
        New-RegKeyTracked 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'
    }}
    @{ Group = 'File Explorer'; Text = 'Hide Home and Gallery'; Default = $false
       Desc = 'Removes both items from the left pane. This PC and your folders stay.'; Action = {
        Set-Reg 'HKCU:\Software\Classes\CLSID\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}' 'System.IsPinnedToNameSpaceTree' 0
        Set-Reg 'HKCU:\Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}' 'System.IsPinnedToNameSpaceTree' 0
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

    @{ Group = 'Graphics & displays'; Text = 'Disable multi-plane overlay (MPO)'; Default = $false
       Desc = 'Fixes black screens, flicker and driver crashes with several monitors or mixed refresh rates. For any graphics card.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode' 5
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'DisableOverlays' 1
        Write-Log "   MPO disabled, takes effect after restart"
    }}

    @{ Group = 'AMD'; Text = 'Disable the AMD user experience program'; Default = $true; Needs = 'Amd'
       Desc = 'Stops the service that sends usage data to AMD. The driver and AMD Software keep working.'; Action = {
        Disable-Svc 'AUEPLauncher'
    }}
    @{ Group = 'AMD'; Text = 'Disable ULPS on AMD graphics'; Default = $false; Needs = 'AmdGpu'
       Desc = 'Keeps the card out of its deepest sleep state. Can fix black screens and wake-up problems, uses more power when idle.'; Action = {
        foreach ($gpu in @($Hw.Gpus | Where-Object { $_.Vendor -eq 'AMD' -and $_.Key })) {
            Set-Reg $gpu.Key 'EnableUlps' 0
            if ((Get-RegText $gpu.Key 'EnableUlps_NA') -ne '') { Set-Reg $gpu.Key 'EnableUlps_NA' '0' 'String' }
        }
    }}
    @{ Group = 'AMD'; Text = 'Keep games on the 3D V-Cache cores'; Default = $true; Needs = 'DualX3D'; First = $true
       Desc = 'For Ryzen X3D with two chiplets: Balanced power plan, 3D V-Cache service and Game Mode on. Needs Xbox Game Bar.'; Action = {
        Set-BalancedPlan
        if (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\amd3dvcacheSvc') { Set-Svc 'amd3dvcacheSvc' 2 }
        else { Write-Log '   ! the 3D V-Cache service is missing, install the AMD chipset driver' }
        Set-Reg 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 1
    }}

    @{ Group = 'Intel'; Text = 'Disable Intel telemetry'; Default = $true; Needs = 'Intel'
       Desc = 'Stops the usage report services installed with Intel Driver & Support Assistant and Arc software.'; Action = {
        Disable-Svc 'ESRV_SVC_QUEENCREEK'
        Disable-Svc 'USER_ESRV_SVC_QUEENCREEK'
        Disable-Svc 'SystemUsageReportSvc_QUEENCREEK'
        Disable-Svc 'ESRV_SVC_WILLAMETTE'
    }}
    @{ Group = 'Intel'; Text = 'Lower idle power on Intel Arc cards'; Default = $false; Needs = 'IntelArc'
       Desc = 'Sets PCI Express link power saving to maximum. ASPM also has to be enabled in the BIOS.'; Action = {
        Set-PowerValue '501a4d13-42af-4429-9fd1-a8218c268e20' 'ee12f906-d277-404b-b6da-e5fa1a576df5' 2 'AC','DC'
    }}

    @{ Group = 'Performance'; Text = 'Ultimate Performance power plan'; Default = $false; Needs = 'NotDualX3D'; First = $true
       Desc = 'CPU minimum 100 %, no core parking, no USB selective suspend. Uses more power and most PCs gain little.'; Action = {
        Set-UltimatePlan
    }}
    @{ Group = 'Performance'; Text = 'Disable Game DVR background recording'; Default = $true
       Desc = 'Stops background capture in games. Game Mode stays on.'; Action = {
        Set-Reg 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled' 0
        Set-Reg "$CU\GameDVR" 'AppCaptureEnabled' 0
        if (-not $Hw.DualX3D) { Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\GameDVR' 'AllowGameDVR' 0 }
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
    @{ Group = 'Performance'; Text = 'Prioritize games'; Default = $true
       Desc = 'Tunes the GPU and multimedia schedulers for games and keeps Game Mode on.'; Action = {
        $mm = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile'
        Set-Reg $mm 'SystemResponsiveness' 10
        Set-Reg $mm 'NetworkThrottlingIndex' 0xffffffff
        Set-Reg "$mm\Tasks\Games" 'GPU Priority' 8
        Set-Reg "$mm\Tasks\Games" 'Priority' 6
        Set-Reg "$mm\Tasks\Games" 'Scheduling Category' 'High' 'String'
        Set-Reg "$mm\Tasks\Games" 'SFIO Priority' 'High' 'String'
        Set-Reg 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 1
    }}
    @{ Group = 'Performance'; Text = 'Hardware GPU scheduling, no power throttling'; Default = $true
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
    @{ Group = 'Performance'; Text = 'Maximum CPU responsiveness on mains power'; Default = $false
       Desc = 'Sets the energy preference of the active power plan to full performance. More heat and power use.'; Action = {
        Set-PowerValue '54533251-82be-4824-96c1-47b60b740d00' '36687f9e-e3a5-4dbf-b1dc-15eb381c6863' 0 'AC'
        Set-PowerValue '54533251-82be-4824-96c1-47b60b740d00' '36687f9e-e3a5-4dbf-b1dc-15eb381c6864' 0 'AC'
    }}
    @{ Group = 'Performance'; Text = 'Disable CPU turbo boost'; Default = $false
       Desc = 'Runs the CPU at its base clock. Cooler and quieter, but clearly slower in games and heavy apps.'; Action = {
        Set-PowerValue '54533251-82be-4824-96c1-47b60b740d00' 'be337238-0d82-4146-a960-4f3749d470c7' 0 'AC','DC'
    }}
    @{ Group = 'Performance'; Text = 'Disable Memory Integrity'; Default = $false
       Desc = 'A bit more FPS in some games, but weaker protection against malicious drivers. Some anti-cheats require it on.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' 'Enabled' 0
    }}
    @{ Group = 'Performance'; Text = 'Disable power saving on network adapters'; Default = $false
       Desc = 'Can fix connections that drop when idle. The PC can no longer be woken over the network.'; Action = {
        foreach ($k in Get-NetworkAdapterKeys) { Set-Reg $k 'PnPCapabilities' 24 }
    }}

    @{ Group = 'Games & input'; Text = 'Optimizations for windowed games'; Default = $true
       Desc = 'Lower latency in windowed and borderless DirectX 10 and 11 games.'; Action = {
        Set-DirectXOption 'SwapEffectUpgradeEnable' '1'
    }}
    @{ Group = 'Games & input'; Text = 'No Sticky Keys popup'; Default = $true
       Desc = 'Pressing Shift five times no longer opens the Sticky Keys prompt.'; Action = {
        Set-Reg 'HKCU:\Control Panel\Accessibility\StickyKeys' 'Flags' '506' 'String'
    }}
    @{ Group = 'Games & input'; Text = 'Disable mouse acceleration'; Default = $false
       Desc = 'The pointer moves the same distance no matter how fast you move the mouse.'; Action = {
        Set-Reg 'HKCU:\Control Panel\Mouse' 'MouseSpeed' '0' 'String'
        Set-Reg 'HKCU:\Control Panel\Mouse' 'MouseThreshold1' '0' 'String'
        Set-Reg 'HKCU:\Control Panel\Mouse' 'MouseThreshold2' '0' 'String'
    }}

    @{ Group = 'System & updates'; Text = 'No automatic restart while signed in'; Default = $true
       Desc = 'Updates still install, but Windows waits for you to restart.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers' 1
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'AUOptions' 4
    }}
    @{ Group = 'System & updates'; Text = 'Do not share updates with other PCs'; Default = $true
       Desc = 'Turns off Delivery Optimization uploads. Updates come straight from Microsoft.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' 'DODownloadMode' 0
    }}
    @{ Group = 'System & updates'; Text = 'No automatic apps from device makers'; Default = $true
       Desc = 'Connecting a mouse, keyboard or headset no longer installs its vendor software.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata' 'PreventDeviceMetadataFromNetwork' 1
        Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer' 'DisableCoInstallers' 1
    }}
    @{ Group = 'System & updates'; Text = 'No driver updates through Windows Update'; Default = $false
       Desc = 'Drivers stay at the version you installed. You have to update them yourself.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'ExcludeWUDriversInQualityUpdate' 1
    }}
    @{ Group = 'System & updates'; Text = 'Disable Fast Startup'; Default = $false
       Desc = 'Shut down turns the PC off completely. Fixes some shutdown and driver problems, starting takes a bit longer.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled' 0
    }}
    @{ Group = 'System & updates'; Text = 'Disable hibernation'; Default = $false
       Desc = 'Frees several GB on the system drive. Also turns off Fast Startup and hibernation on low battery.'; Action = {
        Disable-Hibernation
    }}
    @{ Group = 'System & updates'; Text = 'No network in Modern Standby'; Default = $false; Needs = 'ModernStandby'
       Desc = 'A sleeping laptop stays offline, so the battery lasts longer.'; Action = {
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings\f15576e8-98b7-4186-b944-eafa664402d9' 'ACSettingIndex' 0
        Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings\f15576e8-98b7-4186-b944-eafa664402d9' 'DCSettingIndex' 0
    }}
    @{ Group = 'System & updates'; Text = 'Turn off reserved storage'; Default = $false
       Desc = 'Frees the few GB that Windows keeps for updates. Large updates may then need you to free up space first.'; Action = {
        Disable-ReservedStorage
    }}
    @{ Group = 'System & updates'; Text = 'Block software installed by the motherboard'; Default = $false
       Desc = 'Ignores programs stored in the firmware (WPBT), such as ASUS Armoury Crate or laptop anti-theft tools.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' 'DisableWpbtExecution' 1
    }}
    @{ Group = 'System & updates'; Text = 'No automatic drive encryption'; Default = $false
       Desc = 'Windows does not turn on device encryption by itself. Drives that are already encrypted stay encrypted.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\BitLocker' 'PreventDeviceEncryption' 1
    }}
    @{ Group = 'System & updates'; Text = 'Detailed blue screen'; Default = $false
       Desc = 'Shows the stop code parameters after a crash, which helps to find the cause.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\CrashControl' 'DisplayParameters' 1
    }}
    @{ Group = 'System & updates'; Text = 'Allow long file paths'; Default = $false
       Desc = 'Apps that support it can use paths longer than 260 characters.'; Action = {
        Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled' 1
    }}
)

$script:C = @{
    Bg        = [System.Drawing.Color]::FromArgb(19, 19, 21)
    Surface   = [System.Drawing.Color]::FromArgb(28, 28, 31)
    Card      = [System.Drawing.Color]::FromArgb(34, 34, 38)
    CardHover = [System.Drawing.Color]::FromArgb(44, 44, 50)
    Border    = [System.Drawing.Color]::FromArgb(60, 60, 66)
    Fg        = [System.Drawing.Color]::FromArgb(236, 236, 240)
    Muted     = [System.Drawing.Color]::FromArgb(150, 150, 160)
    Off       = [System.Drawing.Color]::FromArgb(110, 110, 120)
    Accent    = [System.Drawing.Color]::FromArgb(76, 160, 255)
    Button    = [System.Drawing.Color]::FromArgb(0, 103, 192)
    Warn      = [System.Drawing.Color]::FromArgb(255, 185, 60)
}
$fontUI    = New-Object System.Drawing.Font('Segoe UI', 10)
$fontTitle = New-Object System.Drawing.Font('Segoe UI Semibold', 16)
$fontItem  = New-Object System.Drawing.Font('Segoe UI Semibold', 10)
$fontRow   = New-Object System.Drawing.Font('Segoe UI', 9.5)
$fontDesc  = New-Object System.Drawing.Font('Segoe UI', 9)
$fontGroup = New-Object System.Drawing.Font('Segoe UI Semibold', 9)

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Win11 Tweak'
$form.ShowIcon = $false
$work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$form.MinimumSize = New-Object System.Drawing.Size(1000, 640)
$form.StartPosition = 'CenterScreen'
$form.Size = New-Object System.Drawing.Size([Math]::Min(1480, $work.Width), [Math]::Min(900, $work.Height))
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
$listHost.Padding = New-Object System.Windows.Forms.Padding(24, 0, 8, 0)
$listHost.BackColor = $C.Bg
$form.Controls.Add($listHost)

$script:List = New-Object System.Windows.Forms.Panel
$List.Dock = 'Fill'
$List.AutoScroll = $true
$List.BackColor = $C.Bg
$listHost.Controls.Add($List)

$Hint = 'Point at a tweak to see what it does.'
$script:Info = New-Object System.Windows.Forms.Label
$Info.Text = $Hint
$Info.UseMnemonic = $false
$Info.AutoEllipsis = $true
$Info.Dock = 'Bottom'
$Info.Height = 40
$Info.Padding = New-Object System.Windows.Forms.Padding(22, 0, 24, 0)
$Info.TextAlign = 'MiddleLeft'
$form.Controls.Add($Info)

$logHost = New-Object System.Windows.Forms.Panel
$logHost.Dock = 'Bottom'
$logHost.Height = 110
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

$header = New-Object System.Windows.Forms.Panel
$header.Dock = 'Top'
$header.Height = 80
$header.BackColor = $C.Bg
$form.Controls.Add($header)

$headerLeft = New-Object System.Windows.Forms.Panel
$headerLeft.Dock = 'Fill'
$header.Controls.Add($headerLeft)

$title = New-Object System.Windows.Forms.Label
$title.Text = 'Win11 Tweak'
$title.Font = $fontTitle
$title.AutoSize = $true
$title.Location = New-Object System.Drawing.Point(20, 10)
$headerLeft.Controls.Add($title)

$hwLabel = New-Object System.Windows.Forms.Label
$hwLabel.Text = Get-HardwareSummary
$hwLabel.UseMnemonic = $false
$hwLabel.AutoEllipsis = $true
$hwLabel.Font = $fontDesc
$hwLabel.ForeColor = $C.Muted
$hwLabel.SetBounds(24, 44, ($headerLeft.Width - 24), 20)
$hwLabel.Anchor = 'Top,Left,Right'
$headerLeft.Controls.Add($hwLabel)

$toolFlow = New-Object System.Windows.Forms.FlowLayoutPanel
$toolFlow.FlowDirection = 'RightToLeft'
$toolFlow.WrapContents = $false
$toolFlow.Dock = 'Right'
$toolFlow.Width = 780
$toolFlow.Padding = New-Object System.Windows.Forms.Padding(0, 20, 24, 0)
$toolFlow.BackColor = $C.Bg
$header.Controls.Add($toolFlow)

$btnNone = New-Button 'Uncheck all' 'ghost' 110 30
$btnAll  = New-Button 'Check all' 'ghost' 100 30
$btnRec  = New-Button 'Recommended' 'ghost' 120 30
$btnLic  = New-Button 'Activate Windows' 'secondary' 150 30
$script:Search = New-Object System.Windows.Forms.TextBox
$Search.Width = 220
$Search.Margin = New-Object System.Windows.Forms.Padding(0, 3, 4, 0)
$Search.BackColor = $C.Card
$Search.ForeColor = $C.Fg
$Search.BorderStyle = 'FixedSingle'
foreach ($ctl in $btnNone, $btnAll, $btnRec, $btnLic, $Search) { $toolFlow.Controls.Add($ctl) }

function Update-Counts {
    $usable = @($Rows | Where-Object { $_.Available })
    $sel = @($usable | Where-Object { $_.Item.Checked }).Count
    $SelLabel.Text = "$sel of $($usable.Count) tweaks selected"
    $BtnApply.Enabled = $sel -gt 0
    $BtnQuick.Enabled = $sel -gt 0
    foreach ($c in $Cards) {
        $open = @($c.Rows | Where-Object { $_.Available })
        $c.Count.Text = if ($open.Count) { "$(@($open | Where-Object { $_.Item.Checked }).Count) / $($open.Count)" } else { '' }
    }
}

function Set-Checks($Items, [scriptblock]$State) {
    $script:Updating = $true
    foreach ($r in $Items) { if ($r.Shown -and $r.Available) { $r.Item.Checked = [bool](& $State $r) } }
    $script:Updating = $false
    Update-Counts
}

function Show-Info($r) {
    $Info.Text = "$($r.Tweak.Text)$(if ($r.Missing) { " ($($r.Missing))" }): $($r.Tweak.Desc)"
}

function New-Row($t) {
    $missing = Get-MissingReason $t.Needs
    if ($missing) {
        $item = New-Object System.Windows.Forms.Label
        $item.ForeColor = $C.Off
        $item.Padding = New-Object System.Windows.Forms.Padding(15, 0, 0, 0)
        $item.TextAlign = 'MiddleLeft'
    } else {
        $item = New-Object System.Windows.Forms.CheckBox
        $item.Checked = $t.Default
        $item.Cursor = 'Hand'
        $item.Add_CheckedChanged({ if (-not $Updating) { Update-Counts } })
    }
    $item.Text = $t.Text
    $item.UseMnemonic = $false
    $item.AutoEllipsis = $true
    $item.Font = $fontRow
    $item.BackColor = $C.Card
    $row = [pscustomobject]@{ Item = $item; Group = $t.Group; Tweak = $t; Missing = $missing; Available = -not $missing; Shown = $true
                              Kind = $(if ($missing) { 2 } elseif ($t.Default) { 0 } else { 1 })
                              Search = ("$($t.Group) $($t.Text) $($t.Desc)").ToLower() }
    $item.Tag = $row
    $item.Add_Enter({ Show-Info $this.Tag })
    $item.Add_MouseEnter({ $this.BackColor = $C.CardHover; Show-Info $this.Tag })
    $item.Add_MouseLeave({ $this.BackColor = $C.Card })
    return $row
}

function New-Card([string]$Group, $Items) {
    $panel = New-Object System.Windows.Forms.Panel
    $panel.Width = 330
    $panel.BackColor = $C.Card

    $name = New-Object System.Windows.Forms.Label
    $name.Text = $Group
    $name.UseMnemonic = $false
    $name.Font = $fontItem
    $name.ForeColor = $C.Accent
    $name.AutoSize = $true
    $name.Location = New-Object System.Drawing.Point(10, 9)
    $panel.Controls.Add($name)

    $count = New-Object System.Windows.Forms.Label
    $count.Font = $fontDesc
    $count.ForeColor = $C.Muted
    $count.AutoSize = $true
    $count.Location = New-Object System.Drawing.Point((14 + $name.PreferredWidth), 11)
    $panel.Controls.Add($count)

    if (@($Items | Where-Object { $_.Available }).Count) {
        foreach ($spec in @(@('None', 284, { $false }), @('All', 254, { $true }))) {
            $lnk = New-Object System.Windows.Forms.LinkLabel
            $lnk.Text = $spec[0]
            $lnk.Font = $fontDesc
            $lnk.AutoSize = $true
            $lnk.LinkColor = $C.Muted
            $lnk.ActiveLinkColor = $C.Fg
            $lnk.LinkBehavior = 'HoverUnderline'
            $lnk.Location = New-Object System.Drawing.Point($spec[1], 11)
            $lnk.Anchor = 'Top,Right'
            $lnk.Tag = @{ Items = $Items; State = $spec[2] }
            $lnk.Add_LinkClicked({ Set-Checks $this.Tag.Items $this.Tag.State })
            $panel.Controls.Add($lnk)
        }
    }

    $captions = @($null)
    foreach ($spec in @(@('Optional', $C.Warn), @('Not for this PC', $C.Muted))) {
        $cap = New-Object System.Windows.Forms.Label
        $cap.Text = $spec[0]
        $cap.Font = $fontGroup
        $cap.ForeColor = $spec[1]
        $cap.TextAlign = 'BottomLeft'
        $panel.Controls.Add($cap)
        $captions += $cap
    }
    foreach ($r in $Items) { $panel.Controls.Add($r.Item) }
    return [pscustomobject]@{ Panel = $panel; Count = $count; Captions = $captions; Rows = $Items; Height = 0; Column = 0 }
}

function Set-CardSize($Card, [int]$Width) {
    $top = 34
    foreach ($kind in 0..2) {
        $items = @($Card.Rows | Where-Object { $_.Kind -eq $kind -and $_.Shown })
        $caption = $Card.Captions[$kind]
        if ($caption) {
            $caption.Visible = $items.Count -gt 0
            $caption.SetBounds(10, $top, ($Width - 20), 22)
            if ($items.Count) { $top += 24 }
        }
        foreach ($r in $items) {
            $r.Item.SetBounds(12, $top, ($Width - 20), 24)
            $top += 24
        }
    }
    foreach ($r in $Card.Rows) { $r.Item.Visible = $r.Shown }
    $Card.Height = $top + 8
}

function Split-Cards($Items, [int]$Limit, [int]$Gap) {
    $column = 0
    $used = 0
    foreach ($c in $Items) {
        if ($used -gt 0 -and $used + $c.Height -gt $Limit) {
            $column++
            $used = 0
        }
        $c.Column = $column
        $used += $c.Height + $Gap
    }
    return $column + 1
}

function Update-Layout {
    $gap = 12
    $width = $List.Width - [System.Windows.Forms.SystemInformation]::VerticalScrollBarWidth - 8
    if ($width -lt 200) { return }
    $columns = [int][Math]::Max(1, [Math]::Floor(($width + $gap) / (330 + $gap)))
    $cardWidth = [int][Math]::Floor(($width - $gap * ($columns - 1)) / $columns)

    $List.SuspendLayout()
    $shown = @()
    $limit = 0
    foreach ($c in $Cards) {
        $visible = [bool]@($c.Rows | Where-Object { $_.Shown }).Count
        $c.Panel.Visible = $visible
        if (-not $visible) { continue }
        Set-CardSize $c $cardWidth
        $limit = [Math]::Max($limit, $c.Height)
        $shown += $c
    }
    while ((Split-Cards $shown $limit $gap) -gt $columns) { $limit += 8 }

    $scroll = $List.AutoScrollPosition
    $top = 0
    $last = 0
    foreach ($c in $shown) {
        if ($c.Column -ne $last) { $top = 0; $last = $c.Column }
        $c.Panel.SetBounds(($scroll.X + $c.Column * ($cardWidth + $gap)), ($scroll.Y + $top), $cardWidth, $c.Height)
        $top += $c.Height + $gap
    }
    $List.ResumeLayout()
    if ($List.HorizontalScroll.Visible) { $List.PerformLayout() }
}

$script:Rows  = New-Object System.Collections.ArrayList
$script:Cards = New-Object System.Collections.ArrayList
$List.SuspendLayout()
foreach ($t in $Tweaks) { [void]$Rows.Add((New-Row $t)) }
foreach ($g in @($Tweaks | ForEach-Object { $_.Group } | Select-Object -Unique)) {
    $items = @(foreach ($kind in 0..2) { $Rows | Where-Object { $_.Group -eq $g -and $_.Kind -eq $kind } })
    $card = New-Card $g $items
    [void]$Cards.Add($card)
    $List.Controls.Add($card.Panel)
}
$List.ResumeLayout()
$List.Add_Resize({ Update-Layout })

$Search.Add_TextChanged({
    $query = $Search.Text.Trim().ToLower()
    foreach ($r in $Rows) { $r.Shown = $r.Search.Contains($query) }
    $List.AutoScrollPosition = [System.Drawing.Point]::Empty
    Update-Layout
    $Info.Text = if (@($Rows | Where-Object { $_.Shown }).Count) { $Hint } else { 'No tweaks found.' }
})

$btnAll.Add_Click({  Set-Checks $Rows { $true } })
$btnNone.Add_Click({ Set-Checks $Rows { $false } })
$btnRec.Add_Click({  Set-Checks $Rows { param($r) $r.Tweak.Default } })

$BtnFolder.Add_Click({
    New-Item -ItemType Directory -Path $BackupRoot -Force | Out-Null
    Start-Process explorer.exe $BackupRoot
})

function Invoke-Tweaks([bool]$WithBackup) {
    $selected = @($Rows | Where-Object { $_.Item.Checked })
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
        $ordered = @($selected | Where-Object { $_.Tweak.First }) + @($selected | Where-Object { -not $_.Tweak.First })
        foreach ($s in $ordered) {
            Write-Log "> [$($s.Group)] $($s.Tweak.Text)"
            try { & $s.Tweak.Action } catch { Write-Log "   ! $(Get-ErrorText $_)" }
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
    foreach ($ctl in $List, $LogBox) { [void][W11Native]::SetWindowTheme($ctl.Handle, 'DarkMode_Explorer', [NullString]::Value) }
    Update-Layout
    [void]$List.Focus()
})

Update-Counts
Write-Log 'Ready. Pick your tweaks and click "Backup & apply".'
[void]$form.ShowDialog()
