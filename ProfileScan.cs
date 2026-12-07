using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace WpsRemoval
{
    internal enum WpsState { None, NoAccess, Leftovers, Installed }

    internal sealed class ProfileHit
    {
        public string Sid;
        public string Account;
        public string ProfilePath;
        public WpsState State;
        public List<string> Folders = new List<string>();
        public List<string> Findings = new List<string>();
        public bool IsCurrent;
        public bool HasWps { get { return State == WpsState.Installed || State == WpsState.Leftovers; } }
    }

    internal static class ProfileScan
    {
        public static List<ProfileHit> Load()
        {
            var list = new List<ProfileHit>();
            string current = Admin.CurrentSid;
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))
                {
                    if (root != null)
                    {
                        foreach (string sid in root.GetSubKeyNames())
                        {
                            if (!IsUserSid(sid)) continue;
                            string path;
                            using (RegistryKey key = root.OpenSubKey(sid))
                                path = Expand(key == null ? null : key.GetValue("ProfileImagePath") as string);
                            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) continue;
                            list.Add(Make(sid, path, sid.Equals(current, StringComparison.OrdinalIgnoreCase)));
                        }
                    }
                }
            }
            catch (Exception ex) { Logger.Warn("ProfileList: " + ex.Message); }

            if (!list.Any(p => p.IsCurrent) && !string.IsNullOrEmpty(current))
            {
                string self = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (Directory.Exists(self)) list.Add(Make(current, self, true));
            }

            return list
                .OrderByDescending(p => p.State)
                .ThenByDescending(p => p.IsCurrent)
                .ThenBy(p => p.Account, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public static string PathForSid(string sid)
        {
            if (!IsUserSid(sid)) return null;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid))
                {
                    string path = Expand(key == null ? null : key.GetValue("ProfileImagePath") as string);
                    return !string.IsNullOrEmpty(path) && Directory.Exists(path) ? path : null;
                }
            }
            catch { return null; }
        }

        /// <summary>Shared WPS folders that exist (Program Files / ProgramData).</summary>
        public static List<string> MachineFolders()
        {
            return MachineDirs().Where(Directory.Exists).ToList();
        }

        public static IEnumerable<string> MachineDirs()
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pfx86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string[] all =
            {
                Path.Combine(pf, "WPS Office"),
                Path.Combine(pf, "Kingsoft", "WPS Office"),
                Path.Combine(pfx86, "WPS Office"),
                Path.Combine(pfx86, "Kingsoft", "WPS Office"),
                Path.Combine(data, "Kingsoft"),
                Path.Combine(data, "WPS"),
            };
            return all.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Per-user folders WPS writes into; only these are ever deleted in a profile.</summary>
        public static IEnumerable<string> UserDirs(string profile)
        {
            string[] all =
            {
                Path.Combine(profile, "AppData", "Local", "Kingsoft"),
                Path.Combine(profile, "AppData", "Roaming", "kingsoft"),
                Path.Combine(profile, "AppData", "Local", "Temp", "Kingsoft"),
                Path.Combine(profile, "AppData", "Local", "Temp", "WPS Office"),
            };
            return all.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        static ProfileHit Make(string sid, string path, bool current)
        {
            var hit = new ProfileHit
            {
                Sid = sid,
                Account = AccountName(sid, path),
                ProfilePath = path,
                IsCurrent = current
            };
            if (IsUnreadable(path)
                || IsUnreadable(Path.Combine(path, "AppData", "Local"))
                || IsUnreadable(Path.Combine(path, "AppData", "Roaming")))
            {
                hit.State = WpsState.NoAccess;
                return hit;
            }

            foreach (string dir in UserDirs(path))
            {
                if (IsUnreadable(dir))
                {
                    hit.State = WpsState.NoAccess;
                    return hit;
                }
                if (Directory.Exists(dir)) hit.Folders.Add(dir);
            }

            string install = Path.Combine(path, "AppData", "Local", "Kingsoft", "WPS Office");
            string exe;
            if (ContainsExe(install, out exe))
            {
                hit.State = WpsState.Installed;
                AddFinding(hit, exe);
            }
            else if (hit.Folders.Count > 0) hit.State = WpsState.Leftovers;
            NoteRegistry(hit);
            return hit;
        }

        /// <summary>A logged-on account keeps WPS in "Open with" even when the folder scan missed it.</summary>
        static void NoteRegistry(ProfileHit hit)
        {
            try
            {
                if (hit.IsCurrent) NoteHive(hit, Registry.CurrentUser);
                if (!Admin.IsAdmin) return;
                using (RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Default))
                {
                    using (RegistryKey hk = users.OpenSubKey(hit.Sid))
                        if (hk != null) NoteHive(hit, hk);
                    using (RegistryKey classes = users.OpenSubKey(hit.Sid + "_Classes"))
                        if (classes != null) NoteClasses(hit, classes);
                }
            }
            catch { }
        }

        static void NoteHive(ProfileHit hit, RegistryKey root)
        {
            try
            {
                using (RegistryKey kingsoft = root.OpenSubKey(@"Software\Kingsoft"))
                    if (kingsoft != null) AddFinding(hit, @"Software\Kingsoft");
                using (RegistryKey classes = root.OpenSubKey(@"Software\Classes"))
                    if (classes != null) NoteClasses(hit, classes);
            }
            catch { }
        }

        static void NoteClasses(ProfileHit hit, RegistryKey classes)
        {
            foreach (string exe in new[] { "wps.exe", "et.exe", "wpp.exe", "ksolaunch.exe" })
            {
                try
                {
                    using (RegistryKey app = classes.OpenSubKey(@"Applications\" + exe))
                    {
                        if (app == null) continue;
                        string command = null;
                        using (RegistryKey cmd = app.OpenSubKey(@"shell\open\command"))
                            if (cmd != null) command = cmd.GetValue("") as string;
                        AddFinding(hit, string.IsNullOrEmpty(command) ? @"Applications\" + exe : command);
                    }
                }
                catch { }
            }
        }

        static void AddFinding(ProfileHit hit, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (hit.Findings.Any(f => string.Equals(f, text, StringComparison.OrdinalIgnoreCase))) return;
            hit.Findings.Add(text);
            if (hit.State == WpsState.None) hit.State = WpsState.Leftovers;
        }

        static bool ContainsExe(string dir, out string found)
        {
            found = null;
            if (!Directory.Exists(dir)) return false;
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*.exe", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("wps.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        found = file;
                        return true;
                    }
                    if (found == null && (name.Equals("ksolaunch.exe", StringComparison.OrdinalIgnoreCase)
                                          || name.Equals("uninst.exe", StringComparison.OrdinalIgnoreCase)))
                        found = file;
                }
            }
            catch { }
            return found != null;
        }

        /// <summary>True when the folder exists but this account may not read it. A missing folder is not unreadable.</summary>
        static bool IsUnreadable(string path)
        {
            uint attr = GetFileAttributesW(path);
            if (attr == 0xFFFFFFFF)
                return Marshal.GetLastWin32Error() == 5;
            if ((attr & 0x10) == 0) return false;
            try
            {
                foreach (string _ in Directory.EnumerateFileSystemEntries(path)) break;
                return false;
            }
            catch (UnauthorizedAccessException) { return true; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string lpFileName);

        static string AccountName(string sid, string profile)
        {
            try { return ((NTAccount)new SecurityIdentifier(sid).Translate(typeof(NTAccount))).Value; }
            catch { return Path.GetFileName(profile.TrimEnd('\\')); }
        }

        public static bool IsUserSid(string sid)
        {
            if (string.IsNullOrEmpty(sid) || sid.IndexOf('.') >= 0) return false;
            if (!sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) &&
                !sid.StartsWith("S-1-12-", StringComparison.OrdinalIgnoreCase)) return false;
            try { return new SecurityIdentifier(sid).Value.Equals(sid, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static string Expand(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return Environment.ExpandEnvironmentVariables(raw.Trim());
        }
    }
}
