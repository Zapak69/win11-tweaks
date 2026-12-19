using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Win11Tweak
{
    public static class Messages
    {
        const uint LanguageNames = 8;

        public static void UseEnglish()
        {
            var english = new CultureInfo("en-US");
            CultureInfo.DefaultThreadCurrentUICulture = english;
            Thread.CurrentThread.CurrentUICulture = english;
            SetProcessPreferredUILanguages(LanguageNames, "en-US\0", out _);
        }

        public static string Describe(Exception ex) => English(ex.Message, ex is Win32Exception native ? native.NativeErrorCode : ex.HResult);

        public static string English(string message, int code)
        {
            bool translated = message.Any(c => c >= '\u00C0' && (c < '\u2000' || c > '\u206F'));
            return translated ? "Windows error 0x" + code.ToString("X8") : message.Trim();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetProcessPreferredUILanguages(uint flags, string languages, out uint count);
    }
}
