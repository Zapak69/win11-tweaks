using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace Win11Tweak
{
    public static class Reg
    {
        const string DefaultName = "(default)";

        static RegistryKey Hive(string path, out string sub)
        {
            int i = path.IndexOf(":\\", StringComparison.Ordinal);
            if (i < 0) throw new ArgumentException("Invalid registry path: " + path);
            sub = path.Substring(i + 2);
            switch (path.Substring(0, i).ToUpperInvariant())
            {
                case "HKCU": return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
                case "HKLM": return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                default: throw new ArgumentException("Unsupported registry hive: " + path);
            }
        }

        static string ValueName(string name) => name == DefaultName ? "" : name;

        public static bool KeyExists(string path)
        {
            using (var hive = Hive(path, out string sub))
            using (var key = hive.OpenSubKey(sub))
                return key != null;
        }

        public static IEnumerable<string> SubKeys(string path)
        {
            using (var hive = Hive(path, out string sub))
            using (var key = hive.OpenSubKey(sub))
                return key == null ? new string[0] : key.GetSubKeyNames().Where(n => n.All(char.IsDigit)).Select(n => path + "\\" + n).ToArray();
        }

        public static bool TryGet(string path, string name, out object value, out RegistryValueKind kind)
        {
            value = null;
            kind = RegistryValueKind.Unknown;
            name = ValueName(name);
            using (var hive = Hive(path, out string sub))
            using (var key = hive.OpenSubKey(sub))
            {
                if (key == null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
                value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                kind = key.GetValueKind(name);
                return true;
            }
        }

        public static void Set(string path, string name, object value, RegistryValueKind kind)
        {
            using (var hive = Hive(path, out string sub))
            using (var key = hive.CreateSubKey(sub))
                key.SetValue(ValueName(name), value, kind);
        }

        public static void DeleteValue(string path, string name)
        {
            using (var hive = Hive(path, out string sub))
            using (var key = hive.OpenSubKey(sub, true))
                key?.DeleteValue(ValueName(name), false);
        }

        public static void DeleteKey(string path)
        {
            using (var hive = Hive(path, out string sub))
                hive.DeleteSubKeyTree(sub, false);
        }

        public static object FromJournal(object value, RegistryValueKind kind)
        {
            if (value is IDictionary<string, object> wrapped && wrapped.TryGetValue("value", out object inner)) value = inner;
            switch (kind)
            {
                case RegistryValueKind.DWord:
                    return unchecked((int)Convert.ToInt64(value));
                case RegistryValueKind.QWord:
                    return Convert.ToInt64(value);
                case RegistryValueKind.Binary:
                case RegistryValueKind.None:
                    return Items(value).Select(Convert.ToByte).ToArray();
                case RegistryValueKind.MultiString:
                    return Items(value).Select(Convert.ToString).ToArray();
                default:
                    return Convert.ToString(value) ?? "";
            }
        }

        static IEnumerable<object> Items(object value)
        {
            if (value == null) return Enumerable.Empty<object>();
            if (value is IEnumerable list && !(value is string)) return list.Cast<object>();
            return new[] { value };
        }
    }
}
