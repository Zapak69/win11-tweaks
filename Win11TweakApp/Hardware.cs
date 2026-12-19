using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Win11Tweak
{
    public enum Need { None, Amd, AmdGpu, DualX3D, NotDualX3D, Intel, IntelArc, ModernStandby }

    public class Gpu
    {
        public string Vendor { get; set; }
        public string Name { get; set; }
        public string Key { get; set; }
    }

    public class Hardware
    {
        const string ClassRoot = @"HKLM:\SYSTEM\CurrentControlSet\Control\Class\";
        const string DisplayClass = ClassRoot + "{4d36e968-e325-11ce-bfc1-08002be10318}";
        const string NetworkClass = ClassRoot + "{4d36e972-e325-11ce-bfc1-08002be10318}";

        public string CpuVendor { get; set; } = "";
        public string CpuName { get; set; } = "";
        public List<Gpu> Gpus { get; } = new List<Gpu>();
        public bool ModernStandby { get; set; }

        public bool AmdCpu => CpuVendor == "AuthenticAMD";
        public bool IntelCpu => CpuVendor == "GenuineIntel";
        public bool DualX3D => AmdCpu && Regex.IsMatch(CpuName, @"(7900|7950|9900|9950)X3D(?!2)|(7945|9955)HX3D");
        public bool IntelArc => Gpus.Any(g => g.Vendor == "Intel" && Regex.IsMatch(g.Name, @"Arc\S*\s+(Pro\s+)?[AB]\d"));

        public bool HasGpu(string vendor) => Gpus.Any(g => g.Vendor == vendor);

        public string Missing(Need need)
        {
            switch (need)
            {
                case Need.Amd: return AmdCpu || HasGpu("AMD") ? null : "AMD only";
                case Need.AmdGpu: return HasGpu("AMD") ? null : "AMD GPU only";
                case Need.DualX3D: return DualX3D ? null : "Dual-CCD Ryzen X3D only";
                case Need.NotDualX3D: return DualX3D ? "Not for dual-CCD Ryzen X3D" : null;
                case Need.Intel: return IntelCpu || HasGpu("Intel") ? null : "Intel only";
                case Need.IntelArc: return IntelArc ? null : "Intel Arc card only";
                case Need.ModernStandby: return ModernStandby ? null : "Modern Standby only";
                default: return null;
            }
        }

        public string Summary()
        {
            string cpu = CpuName.Length > 0 ? Clean(CpuName) : "not detected";
            string gpu = Gpus.Count > 0 ? string.Join(" + ", Gpus.Select(g => Clean(g.Name))) : "not detected";
            return "CPU: " + cpu + "     GPU: " + gpu;
        }

        static string Clean(string name)
        {
            name = Regex.Replace(name, @"^\d+th Gen |\((R|TM|C)\)|\sCPU\b|\s@.*$|\s\S+-Core Processor|\sw/.*$", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(name, @"\s+", " ").Trim();
        }

        public static Hardware Detect()
        {
            var hw = new Hardware();
            const string cpu = @"HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0";
            hw.CpuVendor = Text(cpu, "VendorIdentifier");
            hw.CpuName = Text(cpu, "ProcessorNameString");
            hw.ModernStandby = Power.ModernStandby();
            try { hw.AddPresentGpus(); }
            catch (Exception ex) when (ex is ManagementException || ex is System.Runtime.InteropServices.COMException || ex is UnauthorizedAccessException) { }
            if (hw.Gpus.Count == 0)
            {
                foreach (string key in Reg.SubKeys(DisplayClass))
                    hw.AddGpu(Text(key, "MatchingDeviceId"), Text(key, "DriverDesc"), key);
            }
            return hw;
        }

        void AddPresentGpus()
        {
            using (var query = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
            using (var found = query.Get())
            {
                foreach (ManagementBaseObject gpu in found)
                {
                    string id = Convert.ToString(gpu["PNPDeviceID"]);
                    string driver = id.Length > 0 ? Text(@"HKLM:\SYSTEM\CurrentControlSet\Enum\" + id, "Driver") : "";
                    AddGpu(id, Convert.ToString(gpu["Name"]), driver.Length > 0 ? ClassRoot + driver : null);
                }
            }
        }

        void AddGpu(string deviceId, string name, string key)
        {
            Match m = Regex.Match(deviceId, @"^PCI\\VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            if (!m.Success) return;
            string vendor;
            switch (m.Groups[1].Value.ToUpperInvariant())
            {
                case "1002": vendor = "AMD"; break;
                case "10DE": vendor = "NVIDIA"; break;
                case "8086": vendor = "Intel"; break;
                default: vendor = "Other"; break;
            }
            Gpus.Add(new Gpu { Vendor = vendor, Name = name, Key = key });
        }

        public static IEnumerable<string> NetworkAdapterKeys()
        {
            return Reg.SubKeys(NetworkClass).Where(k => Regex.IsMatch(Text(k, "DeviceInstanceID"), @"^(PCI|USB)\\", RegexOptions.IgnoreCase));
        }

        static string Text(string path, string name)
        {
            return Reg.TryGet(path, name, out object value, out RegistryValueKind _) ? Convert.ToString(value).Trim() : "";
        }
    }
}
