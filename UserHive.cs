using System;
using Microsoft.Win32;

namespace WpsRemoval
{
    /// <summary>
    /// Opens the target account's registry hive. When this process is a different admin,
    /// HKCU is the admin's hive, so the target is opened under HKEY_USERS instead.
    /// </summary>
    internal sealed class UserHive : IDisposable
    {
        public RegistryKey Root { get; private set; }
        public bool UnloadFailed { get; private set; }
        RegistryKey _base;
        string _loadedName;
        bool _disposeRoot;

        public static UserHive Open(string sid, string profile, RepairReport report)
        {
            var hive = new UserHive();
            string current = Admin.CurrentSid;

            if (!Admin.IsAdmin)
            {
                if (!string.IsNullOrEmpty(current) && sid.Equals(current, StringComparison.OrdinalIgnoreCase))
                {
                    hive.Root = Registry.CurrentUser;
                    return hive;
                }
                report.Fail("No administrator rights for " + sid);
                return hive;
            }

            hive._base = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Default);
            try { hive.Root = hive._base.OpenSubKey(sid, true); }
            catch (Exception ex) { report.Fail("HKU\\" + sid + ": " + ex.Message, ex); }

            if (hive.Root != null)
            {
                hive._disposeRoot = true;
                return hive;
            }

            string dat = System.IO.Path.Combine(profile, "NTUSER.DAT");
            if (!System.IO.File.Exists(dat))
            {
                report.Fail("NTUSER.DAT not found");
                return hive;
            }

            Native.EnablePrivilege("SeBackupPrivilege");
            Native.EnablePrivilege("SeRestorePrivilege");
            int rc = Native.RegLoadKey(Native.HkeyUsers, sid, dat);
            if (rc != 0)
            {
                report.Fail("Cannot load NTUSER.DAT (" + rc + ")");
                return hive;
            }

            hive._loadedName = sid;
            try { hive.Root = hive._base.OpenSubKey(sid, true); }
            catch (Exception ex) { report.Fail("Loaded hive is not readable: " + ex.Message, ex); }
            hive._disposeRoot = hive.Root != null;
            if (hive.Root == null) report.Fail("Loaded hive is not readable");
            return hive;
        }

        public void Dispose()
        {
            if (_disposeRoot && Root != null) Root.Dispose();
            Root = null;
            if (_loadedName != null)
            {
                // A hive left loaded makes Windows give the user a temporary profile at next logon.
                int rc = -1;
                for (int i = 0; i < 10 && rc != 0; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    rc = Native.RegUnLoadKey(Native.HkeyUsers, _loadedName);
                    if (rc != 0) System.Threading.Thread.Sleep(500);
                }
                if (rc != 0)
                {
                    UnloadFailed = true;
                    Logger.Warn("RegUnLoadKey " + _loadedName + " rc=" + rc);
                }
                _loadedName = null;
            }
            if (_base != null) _base.Dispose();
            _base = null;
        }
    }
}
