using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WpsRemoval
{
    internal sealed class RemovalJob
    {
        public List<string> Sids = new List<string>();
        public bool Machine;
        public bool Block;
        public bool Backup;
        public bool Unblock;
        public bool Russian = true;
        public string LogId;

        /// <summary>Arguments for the elevated copy. Passed on the command line so nothing can be swapped on disk in between.</summary>
        public string ToArgs()
        {
            var sb = new StringBuilder("--worker --log " + LogId + " --lang " + (Russian ? "ru" : "en"));
            if (Machine) sb.Append(" --machine");
            if (Block) sb.Append(" --block");
            if (Backup) sb.Append(" --backup");
            if (Unblock) sb.Append(" --unblock");
            foreach (string sid in Sids) sb.Append(" --sid " + sid);
            return sb.ToString();
        }

        public static RemovalJob FromArgs(string[] args)
        {
            var job = new RemovalJob();
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (a == "--machine") job.Machine = true;
                else if (a == "--block") job.Block = true;
                else if (a == "--backup") job.Backup = true;
                else if (a == "--unblock") job.Unblock = true;
                else if (a == "--lang" && next != null) { job.Russian = next != "en"; i++; }
                else if (a == "--log" && next != null) { job.LogId = next; i++; }
                else if (a == "--sid" && next != null) { job.Sids.Add(next); i++; }
                else return null;
            }
            Guid g;
            if (job.LogId == null || !Guid.TryParseExact(job.LogId, "N", out g)) return null;
            if (job.Sids.Any(s => !ProfileScan.IsUserSid(s))) return null;
            job.Sids = job.Sids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return job;
        }
    }

    internal static class JobLog
    {
        public static string Path;
        public static void Write(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            Logger.Info(line);
            if (string.IsNullOrEmpty(Path)) return;
            try { File.AppendAllText(Path, line + Environment.NewLine, new UTF8Encoding(false)); }
            catch { }
        }

        /// <summary>
        /// Log of the elevated run: %SystemRoot%\Logs\WpsRemoval. Users can read there but not create or change
        /// files, so the admin process never writes to a location a user prepared.
        /// </summary>
        public static string ElevatedPath(string logId)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return System.IO.Path.Combine(windows, "Logs", "WpsRemoval", logId + ".log");
        }

        public static string LocalPath(string logId)
        {
            return System.IO.Path.Combine(Logger.LogDirectory, "run-" + logId + ".log");
        }

        public static bool PrepareElevated(string path)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                Directory.CreateDirectory(dir);
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false;
                if (File.Exists(path)) return false;
                File.WriteAllText(path, "", new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }
    }

    internal static class Removal
    {
        static readonly string[] ProcessNames =
        {
            "wps", "et", "wpp", "wpspdf", "ksolaunch", "wpscloudsvr", "wpscenter",
            "wpsoffice", "wpsupdate", "promecefpluginhost", "uninst"
        };

        static readonly string[] ShortcutExt = { ".lnk", ".url" };

        public static int RunWorker(string[] args)
        {
            RemovalJob job = RemovalJob.FromArgs(args);
            if (job == null || !Admin.IsAdmin) return 2;
            string path = JobLog.ElevatedPath(job.LogId);
            if (!JobLog.PrepareElevated(path)) return 2;
            JobLog.Path = path;
            L.Apply(job.Russian, false);
            try { return Execute(job); }
            catch (Exception ex)
            {
                JobLog.Write(ex.Message);
                Logger.Error("removal", ex);
                return 2;
            }
        }

        /// <returns>Exit code of the elevated copy, -2 when the UAC prompt was cancelled, -1 when it could not start.</returns>
        public static int LaunchElevated(RemovalJob job)
        {
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo
                {
                    FileName = Environment.ProcessPath ?? Application.ExecutablePath,
                    Arguments = job.ToArgs(),
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    if (p == null) return -1;
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Win32Exception wex) when (wex.NativeErrorCode == 1223) { return -2; }
            catch (Win32Exception wex) when (wex.NativeErrorCode == 225 || wex.NativeErrorCode == 226) { return 3; }
            catch (Exception ex)
            {
                Logger.Error("elevate", ex);
                return -1;
            }
        }

        public static int Execute(RemovalJob job)
        {
            var report = new RepairReport();
            int cursor = 0;
            Backup.Reset(job.Backup);
            if (job.Backup && !job.Unblock && !Backup.Prepare(report))
                return Finish(report, ref cursor, false);
            bool admin = Admin.IsAdmin;
            if (!admin)
            {
                job.Machine = false;
                job.Block = false;
                job.Unblock = false;
                job.Sids = job.Sids.Where(s => s.Equals(Admin.CurrentSid, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (job.Unblock)
            {
                JobLog.Write(L.T("log.unblock"));
                foreach (string sid in job.Sids.DefaultIfEmpty(""))
                {
                    string profile = sid.Length == 0 ? null : ProfileScan.PathForSid(sid);
                    if (profile == null) { RunBlockScript(true, sid, null, report); continue; }
                    UserHive hive = UserHive.Open(sid, profile, report);
                    try { RunBlockScript(true, sid, profile, report); }
                    finally
                    {
                        hive.Dispose();
                        if (hive.UnloadFailed) report.Fail(L.T("log.hiveStuck"));
                    }
                }
                return Finish(report, ref cursor);
            }

            if (job.Sids.Count == 0 && !job.Machine)
            {
                JobLog.Write(L.T("log.nothing"));
                return 1;
            }

            JobLog.Write(L.T("log.scopeUser"));
            try
            {
                foreach (ProfileHit other in ProfileScan.Load())
                {
                    if (!other.HasWps) continue;
                    if (job.Sids.Any(s => s.Equals(other.Sid, StringComparison.OrdinalIgnoreCase))) continue;
                    JobLog.Write(string.Format(L.T("log.untouched"), other.Account));
                }
            }
            catch { }

            if (job.Machine)
            {
                JobLog.Write(L.T("log.machineScope"));
                JobLog.Write(L.T("log.services"));
                try { WpsLeftoverCleaner.StopWpsServices(report); }
                catch (Exception ex) { report.Fail(ex); }
                Drain(report, ref cursor);
            }

            foreach (string sid in job.Sids)
            {
                string profile = ProfileScan.PathForSid(sid);
                string account = AccountOf(sid, profile);
                JobLog.Write(string.Format(L.T("log.profile"), account));
                if (string.IsNullOrEmpty(profile))
                {
                    report.Fail(L.T("log.noProfile"));
                    Drain(report, ref cursor);
                    continue;
                }
                Backup.Scope = Backup.Safe(account);
                Backup.ContentRoot = profile;
                CleanOne(sid, profile, job.Block, job.Machine, report, ref cursor);
            }

            if (job.Machine)
            {
                JobLog.Write(L.T("log.machine"));
                try { FileAssocRestorer.RestoreMachine(report); }
                catch (Exception ex) { report.Fail(ex); }
                try { WpsLeftoverCleaner.CleanMachine(report); }
                catch (Exception ex) { report.Fail(ex); }
                Backup.Scope = "Machine";
                Backup.ContentRoot = null;
                foreach (string dir in ProfileScan.MachineDirs()) DeleteWpsDir(dir, report);
                DeleteMachineKeys(report);
                Drain(report, ref cursor);
            }

            try { FileAssocRestorer.RefreshShell(job.Machine); } catch { }
            if (!job.Machine) JobLog.Write(L.T("log.iconCache"));
            return Finish(report, ref cursor);
        }

        /// <summary>3 means a security product stopped a step. The window then asks to turn it off and retry.</summary>
        static int Finish(RepairReport report, ref int cursor, bool done = true)
        {
            if (report.BlockedByAntivirus) report.Note(L.T("log.antivirus"));
            Drain(report, ref cursor);
            if (done) JobLog.Write(L.T("log.done"));
            if (report.BlockedByAntivirus) return 3;
            return report.Failed == 0 ? 0 : 1;
        }

        static string AccountOf(string sid, string profile)
        {
            try { return new System.Security.Principal.SecurityIdentifier(sid).Translate(typeof(System.Security.Principal.NTAccount)).Value; }
            catch { return profile == null ? sid : System.IO.Path.GetFileName(profile.TrimEnd('\\')); }
        }

        static void CleanOne(string sid, string profile, bool block, bool machineFixed, RepairReport report, ref int cursor)
        {
            JobLog.Write(L.T("log.processes"));
            KillOwned(sid, report);
            Drain(report, ref cursor);

            JobLog.Write(L.T("log.hive"));
            UserHive hive = UserHive.Open(sid, profile, report);
            try
            {
                Drain(report, ref cursor);
                if (hive.Root != null)
                {
                    JobLog.Write(L.T("log.assoc"));
                    try { FileAssocRestorer.RestoreUser(hive.Root, report, machineFixed); }
                    catch (Exception ex) { report.Fail(ex); }
                    CleanLoadedClasses(sid, report);

                    JobLog.Write(L.T("log.reg"));
                    try { WpsLeftoverCleaner.CleanUser(hive.Root, report, true); }
                    catch (Exception ex) { report.Fail(ex); }
                    DeleteUserKeys(hive.Root, sid, report);
                    Drain(report, ref cursor);
                }

                JobLog.Write(L.T("log.files"));
                int left = 0;
                foreach (string dir in ProfileScan.UserDirs(profile)) left += DeleteWpsDir(dir, report);
                Drain(report, ref cursor);
                if (left > 0) JobLog.Write(L.T("log.locked"));

                JobLog.Write(L.T("log.shortcuts"));
                DeleteShortcuts(hive.Root, profile, report);
                Drain(report, ref cursor);

                if (block && hive.Root != null)
                {
                    JobLog.Write(L.T("log.block"));
                    RunBlockScript(false, sid, profile, report);
                    Drain(report, ref cursor);
                }
            }
            finally
            {
                hive.Dispose();
                if (hive.UnloadFailed) report.Fail(L.T("log.hiveStuck"));
                Drain(report, ref cursor);
            }
        }

        /// <summary>The per-user classes hive is only loaded while that user is signed in.</summary>
        static void CleanLoadedClasses(string sid, RepairReport report)
        {
            if (!Admin.IsAdmin) return;
            try
            {
                using (RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Default))
                using (RegistryKey classes = users.OpenSubKey(sid + "_Classes", true))
                {
                    if (classes != null) FileAssocRestorer.CleanClassesRoot(classes, "HKU_Classes", report);
                }
            }
            catch (Exception ex) { report.Fail("HKU_Classes: " + ex.Message, ex); }
        }

        /// <summary>Stops only processes of this account whose program file is in a WPS folder.</summary>
        static void KillOwned(string sid, RepairReport report)
        {
            if (Admin.IsAdmin) Native.EnablePrivilege("SeDebugPrivilege");
            int killed = 0;
            foreach (string name in ProcessNames)
            {
                Process[] found;
                try { found = Process.GetProcessesByName(name); }
                catch { continue; }
                foreach (Process p in found)
                {
                    try
                    {
                        string owner = Native.SidOf(p);
                        if (owner == null || !owner.Equals(sid, StringComparison.OrdinalIgnoreCase)) continue;
                        string image = Native.ImagePath(p);
                        if (!WpsTraces.LooksLikeWpsPath(image)) continue;
                        if (p.HasExited) continue;
                        p.Kill();
                        p.WaitForExit(4000);
                        killed++;
                        report.Note("Stopped " + image);
                    }
                    catch (Exception ex) { report.Fail(name + " pid " + p.Id + ": " + ex.Message, ex); }
                    finally { p.Dispose(); }
                }
            }
            if (killed == 0) report.Note(L.T("log.noProcesses"));
        }

        static void DeleteUserKeys(RegistryKey root, string sid, RepairReport report)
        {
            string[] keys =
            {
                @"Software\Kingsoft",
                @"Software\WPS",
                @"Software\WPS Office",
                @"Software\WOW6432Node\Kingsoft",
                @"Software\WOW6432Node\WPS",
            };
            string prefix = ReferenceEquals(root, Microsoft.Win32.Registry.CurrentUser) ? "HKCU" : "HKU\\" + sid;
            foreach (string path in keys) DeleteKey(root, path, prefix, "HKCU", null, report);
        }

        static void DeleteMachineKeys(RepairReport report)
        {
            string[] keys = { @"SOFTWARE\Kingsoft", @"SOFTWARE\WPS", @"SOFTWARE\WPS Office" };
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    {
                        string tag = view == RegistryView.Registry64 ? "HKLM" : "HKLM32";
                        string regView = view == RegistryView.Registry64 ? "64" : "32";
                        foreach (string path in keys) DeleteKey(hklm, path, "HKLM", tag, regView, report);
                    }
                }
                catch (Exception ex) { report.Fail(ex); }
            }
        }

        static void DeleteKey(RegistryKey root, string path, string regRoot, string tag, string regView, RepairReport report)
        {
            try
            {
                using (RegistryKey existing = root.OpenSubKey(path))
                    if (existing == null) return;
                if (!Backup.ExportKey(regRoot + "\\" + path, tag + "-" + path.Replace('\\', '-'), regView, report))
                    return;
                root.DeleteSubKeyTree(path, false);
                report.Done("Deleted " + tag + "\\" + path);
            }
            catch (Exception ex) { report.Fail(tag + "\\" + path + ": " + ex.Message, ex); }
        }

        /// <summary>Deletes a folder only when its own name is a WPS one. Returns the number of items left.</summary>
        static int DeleteWpsDir(string dir, RepairReport report)
        {
            if (!Directory.Exists(dir)) return 0;
            string name = System.IO.Path.GetFileName(dir.TrimEnd('\\'));
            bool wpsName = name.Equals("Kingsoft", StringComparison.OrdinalIgnoreCase)
                           || name.Equals("WPS", StringComparison.OrdinalIgnoreCase)
                           || name.Equals("WPS Office", StringComparison.OrdinalIgnoreCase);
            if (!wpsName)
            {
                report.Fail("Refused to delete " + dir);
                return 1;
            }
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            {
                try { Directory.Delete(dir, false); report.Done("Removed link " + dir); return 0; }
                catch (Exception ex) { report.Fail(dir + ": " + ex.Message, ex); return 1; }
            }
            if (!Backup.CopyDirectory(dir, report)) return 1;
            int failed = DeleteTree(dir);
            if (failed == 0 && !Directory.Exists(dir))
            {
                report.Done("Deleted " + dir);
                return 0;
            }
            report.Fail("Left " + Math.Max(failed, 1) + " item(s) in " + dir);
            return Math.Max(failed, 1);
        }

        static void DeleteShortcuts(RegistryKey hive, string profile, RepairReport report)
        {
            string desktop = ShellFolder(hive, "Desktop", profile, System.IO.Path.Combine(profile, "Desktop"));
            string programs = ShellFolder(hive, "Programs", profile,
                System.IO.Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs"));
            var dirs = new List<string>
            {
                desktop,
                System.IO.Path.Combine(profile, "OneDrive", "Desktop"),
                programs,
                System.IO.Path.Combine(programs, "Startup"),
                System.IO.Path.Combine(profile, @"AppData\Roaming\Microsoft\Internet Explorer\Quick Launch"),
                System.IO.Path.Combine(profile, @"AppData\Roaming\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"),
                System.IO.Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows\SendTo"),
            };
            foreach (string dir in dirs.Where(d => d != null).Distinct(StringComparer.OrdinalIgnoreCase))
                DeleteWpsShortcuts(dir, report);

            if (Directory.Exists(programs))
            {
                try
                {
                    foreach (string sub in Directory.GetDirectories(programs))
                        if (IsWpsShortcutName(System.IO.Path.GetFileName(sub))) DeleteShortcutFolder(sub, report);
                }
                catch (Exception ex) { report.Fail(programs + ": " + ex.Message, ex); }
            }
        }

        static bool IsWpsShortcutName(string name)
        {
            return name.StartsWith("WPS", StringComparison.OrdinalIgnoreCase)
                   || name.StartsWith("Kingsoft", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsShortcut(string file)
        {
            return ShortcutExt.Contains(System.IO.Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Only .lnk / .url files named like WPS shortcuts; user documents are never touched.</summary>
        static void DeleteWpsShortcuts(string dir, RepairReport report)
        {
            if (!Directory.Exists(dir)) return;
            try
            {
                foreach (string file in Directory.GetFiles(dir))
                {
                    if (!IsShortcut(file) || !IsWpsShortcutName(System.IO.Path.GetFileName(file))) continue;
                    string parent = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file) ?? "");
                    if (!Backup.CopyFile(file, System.IO.Path.Combine("shortcuts", parent, System.IO.Path.GetFileName(file)), report)) continue;
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                        report.Done("Deleted " + file);
                    }
                    catch (Exception ex) { report.Fail(file + ": " + ex.Message, ex); }
                }
            }
            catch (Exception ex) { report.Fail(dir + ": " + ex.Message, ex); }
        }

        /// <summary>Start-menu folder of WPS: removed only when it holds nothing but shortcuts.</summary>
        static void DeleteShortcutFolder(string dir, RepairReport report)
        {
            try
            {
                List<string> files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).ToList();
                bool onlyShortcuts = files.All(f => IsShortcut(f) || System.IO.Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
                if (!onlyShortcuts)
                {
                    report.Note("Kept " + dir + " (contains other files)");
                    return;
                }
                if (!Backup.CopyDirectory(dir, report)) return;
                if (DeleteTree(dir) == 0) report.Done("Deleted " + dir);
                else report.Fail("Left items in " + dir);
            }
            catch (Exception ex) { report.Fail(dir + ": " + ex.Message, ex); }
        }

        static string ShellFolder(RegistryKey hive, string valueName, string profile, string fallback)
        {
            if (hive == null) return fallback;
            try
            {
                using (RegistryKey key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    string raw = key == null ? null : key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    string expanded = ExpandProfile(raw, profile);
                    if (!string.IsNullOrEmpty(expanded) && Directory.Exists(expanded)) return expanded;
                }
            }
            catch { }
            return fallback;
        }

        /// <summary>%USERPROFILE% is the target's profile, not the admin running this.</summary>
        static string ExpandProfile(string raw, string profile)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            const string token = "%USERPROFILE%";
            string s = raw;
            int i = s.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            while (i >= 0)
            {
                s = s.Remove(i, token.Length).Insert(i, profile);
                i = s.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            }
            if (s.IndexOf('%') >= 0) return null;
            return s;
        }

        static int DeleteTree(string dir)
        {
            int failed = 0;
            try
            {
                foreach (string file in Directory.GetFiles(dir))
                {
                    try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); }
                    catch { failed++; }
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
                    {
                        try { Directory.Delete(sub, false); }
                        catch { failed++; }
                        continue;
                    }
                    failed += DeleteTree(sub);
                }
                File.SetAttributes(dir, FileAttributes.Normal);
                Directory.Delete(dir, false);
            }
            catch { failed++; }
            return failed;
        }

        static void RunBlockScript(bool remove, string sid, string profile, RepairReport report)
        {
            var args = new StringBuilder("/silent");
            if (remove) args.Append(" /remove");
            if (!string.IsNullOrEmpty(sid)) args.Append(" " + sid);
            if (!string.IsNullOrEmpty(profile)) args.Append(" \"" + System.IO.Path.Combine(profile, "AppData", "Local") + "\"");
            int rc = RunEmbeddedBat(args.ToString(), report);
            if (rc == 0) report.Done(L.T(remove ? "log.blockOff" : "log.blockOn"));
            else
            {
                report.Fail(string.Format(L.T("log.blockFail"), rc));
                // A failed or hung block is what the antivirus stops: registry policy and folder locks.
                report.BlockedByAntivirus = true;
            }
        }

        /// <summary>Runs from the admin's own %TEMP%: other users cannot replace the script before it starts.</summary>
        static int RunEmbeddedBat(string arguments, RepairReport report)
        {
            if (!Admin.IsAdmin) return -1;
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WpsRemoval-" + Guid.NewGuid().ToString("N"));
            string bat = System.IO.Path.Combine(dir, "block.bat");
            try
            {
                Directory.CreateDirectory(dir);
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WpsRemoval.blockwps.bat"))
                {
                    if (stream == null) return -1;
                    using (FileStream file = new FileStream(bat, FileMode.CreateNew)) stream.CopyTo(file);
                }
                string cmd = System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe");
                using (Process p = Process.Start(new ProcessStartInfo
                {
                    FileName = cmd,
                    Arguments = "/d /c \"\"" + bat + "\" " + arguments + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }))
                {
                    if (p == null) return -1;
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(120000)) return -1;
                    foreach (string line in output.Split('\n'))
                    {
                        string t = line.Trim();
                        if (t.Length == 0 || t.StartsWith("====")) continue;
                        Logger.Info("  [script] " + t);
                        if (report != null) report.Note(t);
                    }
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Logger.Error("block", ex);
                return -1;
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        static void Drain(RepairReport report, ref int cursor)
        {
            for (int i = cursor; i < report.Lines.Count; i++) JobLog.Write(report.Lines[i]);
            cursor = report.Lines.Count;
        }
    }
}
