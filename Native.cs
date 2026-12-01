using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace WpsRemoval
{
    internal static class Admin
    {
        public static bool IsAdmin
        {
            get
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static string CurrentSid
        {
            get
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return id.User == null ? "" : id.User.Value;
            }
        }

        public static string CurrentAccount
        {
            get
            {
                try { return WindowsIdentity.GetCurrent().Name; }
                catch { return Environment.UserName; }
            }
        }
    }

    internal static class Native
    {
        public static readonly IntPtr HkeyUsers = new IntPtr(unchecked((int)0x80000003));

        const uint SePrivilegeEnabled = 0x2;
        const int TokenAdjustPrivileges = 0x20;
        const int TokenQuery = 0x8;
        const int TokenUser = 1;

        [StructLayout(LayoutKind.Sequential)]
        struct Luid
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TokenPrivileges
        {
            public uint PrivilegeCount;
            public Luid Luid;
            public uint Attributes;
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges newState, int length, IntPtr prev, IntPtr returnLength);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern int RegLoadKey(IntPtr hive, string subKey, string file);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern int RegUnLoadKey(IntPtr hive, string subKey);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool GetTokenInformation(IntPtr token, int cls, IntPtr buffer, int length, out int needed);

        public static void EnablePrivilege(string name)
        {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out token)) return;
            try
            {
                Luid luid;
                if (!LookupPrivilegeValue(null, name, out luid)) return;
                TokenPrivileges tp = new TokenPrivileges
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = SePrivilegeEnabled
                };
                AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally { CloseHandle(token); }
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, System.Text.StringBuilder name, ref int size);

        public static string ImagePath(Process process)
        {
            IntPtr handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, process.Id);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var buffer = new System.Text.StringBuilder(1024);
                int size = buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
            }
            finally { CloseHandle(handle); }
        }

        public static string SidOf(Process process)
        {
            IntPtr handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, process.Id);
            if (handle == IntPtr.Zero) return null;
            try
            {
                IntPtr token;
                if (!OpenProcessToken(handle, TokenQuery, out token)) return null;
                try
                {
                    int needed;
                    GetTokenInformation(token, TokenUser, IntPtr.Zero, 0, out needed);
                    if (needed <= 0) return null;
                    IntPtr buffer = Marshal.AllocHGlobal(needed);
                    try
                    {
                        if (!GetTokenInformation(token, TokenUser, buffer, needed, out needed)) return null;
                        IntPtr sidPtr = Marshal.ReadIntPtr(buffer);
                        return new SecurityIdentifier(sidPtr).Value;
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
                finally { CloseHandle(token); }
            }
            finally { CloseHandle(handle); }
        }
    }
}
