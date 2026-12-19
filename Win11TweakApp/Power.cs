using System;
using System.Runtime.InteropServices;

namespace Win11Tweak
{
    public static class Power
    {
        public static Guid ActivePlan()
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr p) != 0) return Guid.Empty;
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); }
            finally { LocalFree(p); }
        }

        public static bool Activate(Guid plan) => PowerSetActiveScheme(IntPtr.Zero, ref plan) == 0;

        public static bool Read(Guid plan, Guid sub, Guid setting, bool ac, out uint value)
        {
            return (ac ? PowerReadACValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, out value)
                       : PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, out value)) == 0;
        }

        public static bool Write(Guid plan, Guid sub, Guid setting, bool ac, uint value)
        {
            return (ac ? PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, value)
                       : PowerWriteDCValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, value)) == 0;
        }

        public static bool ModernStandby()
        {
            var capabilities = new byte[256];
            return GetPwrCapabilities(capabilities) && capabilities[20] != 0;
        }

        [DllImport("powrprof.dll")]
        static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);

        [DllImport("powrprof.dll")]
        static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);

        [DllImport("powrprof.dll")]
        static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);

        [DllImport("powrprof.dll")]
        static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);

        [DllImport("powrprof.dll")]
        static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);

        [DllImport("powrprof.dll")]
        static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);

        [DllImport("powrprof.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool GetPwrCapabilities([Out] byte[] capabilities);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);
    }
}
