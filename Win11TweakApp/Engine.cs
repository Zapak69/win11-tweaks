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
        static readonly Regex GuidPattern = new Regex(@"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
        static readonly string SystemDir = Environment.SystemDirectory;
        static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        readonly List<Change> changes = new List<Change>();

        public Action<string> Output = _ => { };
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
                Log("   ! " + path + "\\" + name + " : " + ex.Message);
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
                Log("   ! " + path + " : " + ex.Message);
            }
        }

        public virtual void DisableService(string name)
        {
            using (var service = new ServiceController(name))
            {
                ServiceControllerStatus status;
                try { status = service.Status; }
                catch (InvalidOperationException) { return; }

                SetReg(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + name, "Start", 4);
                if (status == ServiceControllerStatus.Running)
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
            Log("   service " + name + " -> disabled");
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

        public virtual void UltimatePowerPlan()
        {
            string current = FindGuid(PowerCfg("/getactivescheme"));
            if (current == null)
            {
                Log("   ! the active power plan could not be read, skipped");
                return;
            }
            AddChange(new Change { Type = "Power", Guid = current });

            string plan = FindGuid(PowerCfg("-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61"));
            if (plan == null)
            {
                PowerCfg("/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
                Log("   active plan: High Performance");
                return;
            }
            PowerCfg("/setactive " + plan);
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
                "} catch { $_.Exception.Message }",
                line => result = result == null || line == "OK" ? line : result + " " + line);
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
            foreach (Tweak tweak in tweaks)
            {
                Log("> [" + tweak.Group + "] " + tweak.Text);
                try { tweak.Action(this); }
                catch (Exception ex) { Log("   ! " + ex.Message); }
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
                catch (Exception ex) { Log("   ! " + c.Path + "\\" + c.Name + ": " + ex.Message); }
            }
            Log("Registry, services and power settings restored.");
            if (apps.Count > 0)
            {
                Log("Removed apps cannot be restored automatically - reinstall them from the Microsoft Store if needed:");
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
                    if (!System.Guid.TryParse(c.Guid, out System.Guid plan))
                        throw new InvalidOperationException("invalid power plan in the journal");
                    PowerCfg("/setactive " + plan);
                    Log("   power plan restored");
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
                          "[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false\n" + script;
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
