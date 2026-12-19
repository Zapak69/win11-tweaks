using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Win11Tweak
{
    public class Change
    {
        public string Type { get; set; }
        public string Path { get; set; }
        public string Name { get; set; }
        public bool Existed { get; set; }
        public object Value { get; set; }
        public string Kind { get; set; }
        public string Guid { get; set; }
    }

    public class Engine
    {
        const string OwnPlan = "57313154-7765-4b61-8b2c-0f6e1d9a4c35";
        const string BalancedPlan = "381b4222-f694-41f0-9685-ff5bb260df2e";
        const string TaskRoot = @"\Microsoft\Windows\";

        public const string OneDriveScript = @"$uninstall = 'Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe'
$entries = @(""HKLM:\SOFTWARE\$uninstall"", ""HKLM:\SOFTWARE\WOW6432Node\$uninstall"", ""HKCU:\Software\$uninstall"" | Where-Object { Test-Path $_ })
$folders = @(@($env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial) +
    @(Get-ChildItem 'HKCU:\Software\Microsoft\OneDrive\Accounts' -ErrorAction SilentlyContinue | ForEach-Object { $_.GetValue('UserFolder') }) |
    Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique)
foreach ($name in 'Desktop', 'MyDocuments', 'MyPictures', 'MyMusic', 'MyVideos') {
    $path = [Environment]::GetFolderPath($name)
    if (@($folders | Where-Object { $path.StartsWith(""$_\"", 'OrdinalIgnoreCase') }).Count) { ""SKIP|$($name -replace '^My')""; return }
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
            if (""$((Get-Item $entry).GetValue('UninstallString'))"" -notmatch '^""?(.+?\.exe)""?\s*(.*)$') { continue }
            $setup = $Matches[1]
            $arguments = if ($Matches[2]) { $Matches[2] } else { '/uninstall' }
            $signature = Get-AuthenticodeSignature -LiteralPath $setup -ErrorAction SilentlyContinue
            if (""$($signature.Status)"" -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation,') { continue }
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
    Where-Object { ""$($_.GetValue(''))"" -like 'OneDrive*' } | ForEach-Object { ""HIDE|$($_.PSChildName)"" }";

        static readonly Regex GuidPattern = new Regex(@"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
        static readonly string SystemDir = Environment.SystemDirectory;
        static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        readonly List<Change> changes = new List<Change>();

        public Action<string> Output = _ => { };
        public Hardware Hw = new Hardware();
        public string BackupRoot { get; }
        public string Session { get; private set; }

        public Engine(string backupRoot)
        {
            BackupRoot = backupRoot;
        }

        public static string DefaultBackupRoot()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            bool inTemp = TempFolders().Concat(new[] { Path.Combine(local, "Temp") }).Any(t => IsInside(baseDir, t));
            return Path.Combine(inTemp ? Path.Combine(local, "Win11Tweak") : baseDir, "Backups");
        }

        static IEnumerable<string> TempFolders()
        {
            return new[] { Path.GetTempPath(), Path.Combine(WindowsDir, "Temp") };
        }

        static bool IsInside(string path, string folder)
        {
            string p = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            string f = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
        }

        public virtual void Log(string message)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message;
            Output(line);
            if (Session == null) return;
            try { File.AppendAllText(Path.Combine(Session, "log.txt"), line + "\r\n", Encoding.UTF8); }
            catch (IOException) { }
        }

        void AddChange(Change change)
        {
            changes.Add(change);
            SaveJournal();
        }

        void SaveJournal()
        {
            var rows = changes.Select(c =>
            {
                var d = new Dictionary<string, object> { { "Type", c.Type } };
                switch (c.Type)
                {
                    case "Reg":
                        d["Path"] = c.Path;
                        d["Name"] = c.Name;
                        d["Existed"] = c.Existed;
                        d["Value"] = c.Value;
                        d["Kind"] = c.Kind;
                        break;
                    case "RegKey": d["Path"] = c.Path; break;
                    case "Power": d["Guid"] = c.Guid; break;
                    case "PowerValue":
                        d["Guid"] = c.Guid;
                        d["Path"] = c.Path;
                        d["Name"] = c.Name;
                        d["Value"] = c.Value;
                        break;
                    case "Task": d["Path"] = c.Path; break;
                    case "Appx": d["Name"] = c.Name; break;
                }
                return d;
            }).ToArray();

            string file = Path.Combine(Session, "changes.json");
            string temp = file + ".tmp";
            File.WriteAllText(temp, Serializer().Serialize(rows), new UTF8Encoding(true));
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }

        static JavaScriptSerializer Serializer() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static List<Change> LoadJournal(string path)
        {
            object root = Serializer().DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
            object[] rows = root as object[] ?? new[] { root };
            return rows.OfType<Dictionary<string, object>>().Select(d =>
            {
                object Get(string key) => d.TryGetValue(key, out object v) ? v : null;
                return new Change
                {
                    Type = Get("Type") as string,
                    Path = Get("Path") as string,
                    Name = Get("Name") as string,
                    Existed = Get("Existed") is bool b && b,
                    Value = Get("Value"),
                    Kind = Get("Kind") as string,
                    Guid = Get("Guid") as string
                };
            }).ToList();
        }

        public void SetReg(string path, string name, int value) => SetReg(path, name, value, RegistryValueKind.DWord);

        public void SetReg(string path, string name, string value) => SetReg(path, name, value, RegistryValueKind.String);

        public virtual void SetReg(string path, string name, object value, RegistryValueKind kind)
        {
            try
            {
                bool existed = Reg.TryGet(path, name, out object old, out RegistryValueKind oldKind);
                AddChange(new Change
                {
                    Type = "Reg",
                    Path = path,
                    Name = name,
                    Existed = existed,
                    Value = old,
                    Kind = existed ? oldKind.ToString() : null
                });
                Reg.Set(path, name, value, kind);
            }
            catch (Exception ex)
            {
                Log("   ! " + path + "\\" + name + " : " + Messages.Describe(ex));
            }
        }

        public virtual void CreateKey(string path)
        {
            try
            {
                if (Reg.KeyExists(path)) return;
                AddChange(new Change { Type = "RegKey", Path = path });
                Reg.Set(path, "", "", RegistryValueKind.String);
            }
            catch (Exception ex)
            {
                Log("   ! " + path + " : " + Messages.Describe(ex));
            }
        }

        public void DisableService(string name) => SetService(name, 4);

        public virtual void SetService(string name, int start)
        {
            using (var service = new ServiceController(name))
            {
                ServiceControllerStatus status;
                try { status = service.Status; }
                catch (InvalidOperationException) { return; }

                SetReg(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + name, "Start", start);
                if (start == 4 && status == ServiceControllerStatus.Running)
                {
                    try
                    {
                        service.Stop();
                        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException || ex is System.ServiceProcess.TimeoutException)
                    {
                        Log("   service " + name + " is still running, it will not start after a restart");
                    }
                }
            }
            Log("   service " + name + " -> " + (start == 4 ? "disabled" : start == 3 ? "manual" : "automatic"));
        }

        public virtual void DisableTask(string path)
        {
            dynamic task = FindTask(path);
            if (task == null || !task.Enabled) return;
            AddChange(new Change { Type = "Task", Path = path });
            task.Enabled = false;
            Log("   task " + path.Substring(path.LastIndexOf('\\') + 1) + " -> disabled");
        }

        static dynamic FindTask(string path)
        {
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            scheduler.Connect();
            try { return scheduler.GetFolder("\\").GetTask(path); }
            catch (IOException) { return null; }
        }

        public virtual void SetPowerValue(string sub, string setting, int value, params string[] sources)
        {
            Guid plan = Power.ActivePlan();
            foreach (string source in sources)
            {
                if (!Power.Read(plan, new Guid(sub), new Guid(setting), source == "AC", out uint old))
                {
                    Log("   ! this power setting is not available on this PC");
                    return;
                }
                AddChange(new Change { Type = "PowerValue", Guid = plan.ToString(), Path = sub + "\\" + setting, Name = source, Value = old });
                if (!Power.Write(plan, new Guid(sub), new Guid(setting), source == "AC", (uint)value))
                    Log("   ! the power setting could not be changed");
            }
            Power.Activate(plan);
        }

        public virtual void SetDirectXOption(string name, string value)
        {
            const string key = @"HKCU:\Software\Microsoft\DirectX\UserGpuPreferences";
            const string setting = "DirectXUserGlobalSettings";
            string current = Reg.TryGet(key, setting, out object old, out RegistryValueKind _) ? Convert.ToString(old) : "";
            var options = current.Split(';').Where(o => o.Length > 0 && !o.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)).ToList();
            options.Add(name + "=" + value);
            SetReg(key, setting, string.Join(";", options) + ";");
        }

        public virtual void DisableHibernation()
        {
            if (!Reg.TryGet(@"HKLM:\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", out object on, out RegistryValueKind _) ||
                Convert.ToInt32(on) == 0)
            {
                Log("   hibernation is already off");
                return;
            }
            AddChange(new Change { Type = "Hibernate" });
            PowerCfg("/hibernate off");
            Log("   hibernation off");
        }

        public virtual void DisableReservedStorage()
        {
            string result = null;
            RunPowerShell(
                "try {\n" +
                "  if ((Get-WindowsReservedStorageState -ErrorAction Stop | Out-String) -notmatch 'Enabled') { 'OFF' }\n" +
                "  else { Set-WindowsReservedStorageState -State Disabled -ErrorAction Stop | Out-Null; 'OK' }\n" +
                "} catch { Report $_ }", line => result = Reported(line));
            if (result == "OK") AddChange(new Change { Type = "ReservedStorage" });
            Log(result == "OK" ? "   reserved storage off"
                : result == "OFF" ? "   reserved storage is already off"
                : "   ! reserved storage could not be turned off: " + (result ?? "no response from PowerShell"));
        }

        public virtual void UninstallOneDrive()
        {
            RunPowerShell(OneDriveScript, line =>
            {
                string[] parts = line.Split(new[] { '|' }, 2);
                if (parts.Length != 2) return;
                switch (parts[0])
                {
                    case "SKIP":
                        Log("   ! OneDrive backs up your " + parts[1] + " folder. Turn that off in the OneDrive settings first, nothing was changed");
                        break;
                    case "FAIL":
                        Log("   ! " + parts[1]);
                        break;
                    case "NONE":
                        Log("   OneDrive is not installed");
                        break;
                    case "OK":
                        AddChange(new Change { Type = "Appx", Name = "Microsoft OneDrive (onedrive.com/download)" });
                        Log("   OneDrive uninstalled, files in its folder were kept");
                        break;
                    case "HIDE":
                        SetReg(@"HKCU:\Software\Classes\CLSID\" + parts[1], "System.IsPinnedToNameSpaceTree", 0);
                        break;
                }
            });
        }

        public virtual void DisableGameBarLinks()
        {
            string found = null;
            RunPowerShell("if (Get-AppxPackage -Name 'Microsoft.XboxGamingOverlay') { 'installed' }", l => found = l);
            if (found == "installed")
            {
                Log("   Xbox Game Bar is installed - ms-gamebar links left unchanged");
                return;
            }
            SetReg(@"HKCU:\Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0);
            foreach (string protocol in new[] { "ms-gamebar", "ms-gamingoverlay" })
            {
                string key = @"HKCU:\Software\Classes\" + protocol;
                SetReg(key, "URL Protocol", "");
                SetReg(key, "NoOpenWith", "");
                CreateKey(key + @"\shell\open\command");
                SetReg(key + @"\shell\open\command", "(default)", Path.Combine(SystemDir, "systray.exe"));
            }
            Log("   ms-gamebar links now do nothing (no \"get an app\" popup)");
        }

        public virtual void RemoveApps(params string[] patterns)
        {
            string script =
                "$patterns = @(" + string.Join(",", patterns.Select(Quote)) + ")\n" +
                "foreach ($p in $patterns) {\n" +
                "  foreach ($pkg in @(Get-AppxPackage -AllUsers -Name $p)) {\n" +
                "    try { Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction Stop; \"OK|$($pkg.Name)\" }\n" +
                "    catch { \"FAIL|$($pkg.Name)\" }\n" +
                "  }\n" +
                "}\n" +
                "foreach ($pkg in @(Get-AppxProvisionedPackage -Online)) {\n" +
                "  $name = $pkg.DisplayName\n" +
                "  if (@($patterns | Where-Object { $name -like $_ }).Count) {\n" +
                "    Remove-AppxProvisionedPackage -Online -PackageName $pkg.PackageName | Out-Null\n" +
                "  }\n" +
                "}";
            RunPowerShell(script, line =>
            {
                string[] parts = line.Split(new[] { '|' }, 2);
                if (parts.Length != 2) return;
                if (parts[0] == "OK")
                {
                    File.AppendAllText(Path.Combine(Session, "removed_apps.txt"), parts[1] + "\r\n", Encoding.UTF8);
                    AddChange(new Change { Type = "Appx", Name = parts[1] });
                    Log("   removed: " + parts[1]);
                }
                else if (parts[0] == "FAIL")
                {
                    Log("   ! could not remove " + parts[1]);
                }
            });
        }

        bool RememberPlan()
        {
            Guid current = Power.ActivePlan();
            if (current == Guid.Empty)
            {
                Log("   ! the active power plan could not be read, skipped");
                return false;
            }
            AddChange(new Change { Type = "Power", Guid = current.ToString() });
            return true;
        }

        public virtual void BalancedPowerPlan()
        {
            if (!RememberPlan()) return;
            Log(Power.Activate(new Guid(BalancedPlan)) ? "   active plan: Balanced" : "   ! the Balanced power plan was not found");
        }

        public virtual void UltimatePowerPlan()
        {
            if (!RememberPlan()) return;
            if (!PowerCfg("/list").ToLowerInvariant().Contains(OwnPlan))
                PowerCfg("-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 " + OwnPlan);
            if (!Power.Activate(new Guid(OwnPlan)))
            {
                Log(Power.Activate(new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"))
                    ? "   active plan: High Performance" : "   ! no high performance plan is available on this PC");
                return;
            }
            Log("   active plan: Ultimate Performance");
            PowerCfg("-setacvalueindex scheme_current sub_processor PROCTHROTTLEMIN 100");
            PowerCfg("-setacvalueindex scheme_current sub_processor CPMINCORES 100");
            PowerCfg("-setacvalueindex scheme_current sub_disk DISKIDLE 0");
            PowerCfg("-setacvalueindex scheme_current 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
            PowerCfg("/setactive scheme_current");
            Log("   CPU min 100 %, core parking off, USB selective suspend off");
        }

        public virtual void CleanTemp()
        {
            foreach (string folder in TempFolders()) DeleteContents(folder);
            Log("   temporary files deleted (files in use skipped)");
        }

        static void DeleteContents(string folder)
        {
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(folder).GetFileSystemInfos(); }
            catch (Exception ex) when (IsFileError(ex)) { return; }

            foreach (FileSystemInfo entry in entries)
            {
                try
                {
                    bool link = (entry.Attributes & FileAttributes.ReparsePoint) != 0;
                    if (entry is DirectoryInfo dir)
                    {
                        if (IsInside(AppDomain.CurrentDomain.BaseDirectory, dir.FullName)) continue;
                        if (!link) DeleteContents(dir.FullName);
                        dir.Delete(false);
                    }
                    else
                    {
                        if (!link && (entry.Attributes & FileAttributes.ReadOnly) != 0) entry.Attributes = FileAttributes.Normal;
                        entry.Delete();
                    }
                }
                catch (Exception ex) when (IsFileError(ex)) { }
            }
        }

        static bool IsFileError(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException;

        void StartSession(string suffix)
        {
            string folder = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + suffix);
            Directory.CreateDirectory(folder);
            Session = folder;
            changes.Clear();
            SaveJournal();
        }

        public void NewSession()
        {
            StartSession("_no-backup");
            Log("=== NO BACKUP (change journal only) -> " + Session);
        }

        public bool NewBackup()
        {
            StartSession("");
            Log("=== BACKUP -> " + Session);
            Log("Creating a system restore point (this can take up to a minute)...");

            string result = null;
            RunPowerShell(
                "try {\n" +
                "  $k = 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore'\n" +
                "  if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }\n" +
                "  New-ItemProperty -Path $k -Name 'SystemRestorePointCreationFrequency' -Value 0 -PropertyType DWord -Force | Out-Null\n" +
                "  Enable-ComputerRestore -Drive \"$env:SystemDrive\\\" -ErrorAction Stop\n" +
                "  Checkpoint-Computer -Description " + Quote("Win11Tweak " + DateTime.Now.ToString("yyyy-MM-dd HH:mm")) +
                " -RestorePointType MODIFY_SETTINGS -ErrorAction Stop\n" +
                "  'OK'\n" +
                "} catch { Report $_ }", line => result = Reported(line));
            bool ok = result == "OK";
            Log(ok ? "   restore point created" : "   ! restore point could not be created: " + (result ?? "no response from PowerShell"));

            Log("Exporting registry...");
            string regDir = Path.Combine(Session, "registry");
            Directory.CreateDirectory(regDir);
            foreach (var item in new Dictionary<string, string>
            {
                { "HKCU_Explorer", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer" },
                { "HKCU_CDM", @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" },
                { "HKCU_Search", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Search" },
                { "HKCU_Themes", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes" },
                { "HKCU_Desktop", @"HKCU\Control Panel\Desktop" },
                { "HKCU_Policies", @"HKCU\Software\Policies" },
                { "HKCU_DWM", @"HKCU\Software\Microsoft\Windows\DWM" },
                { "HKCU_GameConfig", @"HKCU\System\GameConfigStore" },
                { "HKLM_Policies", @"HKLM\SOFTWARE\Policies" },
                { "HKLM_DataCollect", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection" }
            })
            {
                Run(Path.Combine(SystemDir, "reg.exe"),
                    "export \"" + item.Value + "\" \"" + Path.Combine(regDir, item.Key + ".reg") + "\" /y");
            }

            RunPowerShell(
                "$dir = " + Quote(Session) + "\n" +
                "Get-AppxPackage -AllUsers | Select-Object Name, Version | Sort-Object Name | Format-Table -AutoSize |\n" +
                "  Out-String -Width 300 | Set-Content -LiteralPath (Join-Path $dir 'apps_before.txt') -Encoding UTF8\n" +
                "Get-CimInstance Win32_Service | Select-Object Name, StartMode, State |\n" +
                "  Export-Csv -LiteralPath (Join-Path $dir 'services_before.csv') -NoTypeInformation -Encoding UTF8");
            File.WriteAllText(Path.Combine(Session, "powerplan_before.txt"), PowerCfg("/getactivescheme"), Encoding.UTF8);

            Log("Backup complete.");
            return ok;
        }

        public void Apply(IEnumerable<Tweak> tweaks)
        {
            Log("=== APPLYING TWEAKS");
            foreach (Tweak tweak in tweaks.OrderByDescending(t => t.First))
            {
                Log("> [" + tweak.Group + "] " + tweak.Text);
                try { tweak.Action(this); }
                catch (Exception ex) { Log("   ! " + Messages.Describe(ex)); }
            }
            RestartExplorer();
            Log("=== DONE. Change journal: " + Session);
        }

        public void Restore(string journalPath)
        {
            List<Change> items = LoadJournal(journalPath);
            Log("=== RESTORE from " + journalPath + " (" + items.Count + " entries)");
            items.Reverse();
            var apps = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Change c in items)
            {
                try { RestoreChange(c, apps); }
                catch (Exception ex) { Log("   ! " + c.Path + "\\" + c.Name + ": " + Messages.Describe(ex)); }
            }
            Log("Registry, services, scheduled tasks and power settings restored.");
            if (apps.Count > 0)
            {
                Log("Removed apps cannot be restored automatically - reinstall them yourself if needed:");
                foreach (string app in apps) Log("   - " + app);
            }
            Log("For a full rollback you can also use the restore point: rstrui.exe");
        }

        void RestoreChange(Change c, ISet<string> apps)
        {
            switch (c.Type)
            {
                case "Reg":
                    if (c.Existed)
                    {
                        var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), c.Kind);
                        Reg.Set(c.Path, c.Name, Reg.FromJournal(c.Value, kind), kind);
                    }
                    else
                    {
                        Reg.DeleteValue(c.Path, c.Name);
                    }
                    break;
                case "RegKey":
                    if (!c.Path.StartsWith(@"HKCU:\Software\Classes\", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("unexpected key in the journal, left unchanged");
                    Reg.DeleteKey(c.Path);
                    break;
                case "Power":
                    if (!Guid.TryParse(c.Guid, out Guid plan))
                        throw new InvalidOperationException("invalid power plan in the journal");
                    PowerCfg("/setactive " + plan);
                    Log("   power plan restored");
                    break;
                case "PowerValue":
                    Guid owner = new Guid(c.Guid);
                    string[] ids = c.Path.Split('\\');
                    if (!Power.Write(owner, new Guid(ids[0]), new Guid(ids[1]), c.Name == "AC", Convert.ToUInt32(c.Value)))
                        throw new InvalidOperationException("the power plan no longer exists");
                    if (Power.ActivePlan() == owner) Power.Activate(owner);
                    break;
                case "Task":
                    if (!c.Path.StartsWith(TaskRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("unexpected task in the journal, left unchanged");
                    dynamic task = FindTask(c.Path);
                    if (task != null) task.Enabled = true;
                    break;
                case "Hibernate":
                    PowerCfg("/hibernate on");
                    Log("   hibernation on");
                    break;
                case "ReservedStorage":
                    RunPowerShell("Set-WindowsReservedStorageState -State Enabled | Out-Null");
                    Log("   reserved storage on");
                    break;
                case "Appx":
                    apps.Add(c.Name);
                    break;
            }
        }

        public void RestartExplorer()
        {
            Log("Restarting Explorer...");
            int session = Process.GetCurrentProcess().SessionId;
            foreach (Process p in Process.GetProcessesByName("explorer").Where(p => p.SessionId == session))
            {
                try { p.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
            }
            Thread.Sleep(2000);
            if (!Process.GetProcessesByName("explorer").Any(p => p.SessionId == session))
                Process.Start(Path.Combine(WindowsDir, "explorer.exe"));
        }

        static string Reported(string line)
        {
            string[] parts = line.Split(new[] { '|' }, 2);
            return parts.Length == 2 && int.TryParse(parts[0], out int code) ? Messages.English(parts[1], code) : line;
        }

        static string FindGuid(string text)
        {
            Match m = GuidPattern.Match(text ?? "");
            return m.Success ? m.Value : null;
        }

        static string Quote(string text) => "'" + text.Replace("'", "''") + "'";

        static string PowerCfg(string arguments) => Run(Path.Combine(SystemDir, "powercfg.exe"), arguments);

        static void RunPowerShell(string script, Action<string> onLine = null)
        {
            string full = "$ProgressPreference = 'SilentlyContinue'\n" +
                          "$ErrorActionPreference = 'SilentlyContinue'\n" +
                          "[Threading.Thread]::CurrentThread.CurrentUICulture = 'en-US'\n" +
                          "[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false\n" +
                          "function Report($e) { \"$($e.Exception.HResult)|$($e.Exception.Message -replace '\\s+', ' ')\" }\n" + script;
            Run(Path.Combine(SystemDir, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(full)), onLine, Encoding.UTF8);
        }

        static string Run(string file, string arguments, Action<string> onLine = null, Encoding encoding = null)
        {
            var info = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = encoding
            };
            var output = new StringBuilder();
            using (Process p = Process.Start(info))
            {
                p.ErrorDataReceived += (s, e) => { };
                p.BeginErrorReadLine();
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    output.AppendLine(line);
                    if (line.Trim().Length > 0) onLine?.Invoke(line.Trim());
                }
                p.WaitForExit();
            }
            return output.ToString();
        }
    }
}
