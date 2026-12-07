using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace WpsRemoval
{
    /// <summary>
    /// Copies what is about to be removed into WpsBackup-дата next to this program.
    /// A file is removed only after its copy has been written.
    /// </summary>
    internal static class Backup
    {
        public static bool Enabled;
        public static string ContentRoot;
        public static string Scope = "files";

        static string _root;

        public static void Reset(bool enabled)
        {
            Enabled = enabled;
            _root = null;
            ContentRoot = null;
            Scope = "files";
        }

        public static string Folder { get { return _root; } }

        public static bool Prepare(RepairReport report)
        {
            if (!Enabled) return true;
            if (_root != null) return true;
            try
            {
                string exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe)) exe = System.Windows.Forms.Application.ExecutablePath;
                string dir = Path.GetDirectoryName(exe);
                if (string.IsNullOrEmpty(dir)) throw new IOException("exe");
                string dest = Path.Combine(dir, "WpsBackup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(dest);
                if ((File.GetAttributes(dest) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException(dest);
                File.WriteAllText(Path.Combine(dest, "readme.txt"),
                    "Copy of files removed by WPS Removal." + Environment.NewLine + "Made by Slayer NSK" + Environment.NewLine,
                    new UTF8Encoding(false));
                _root = dest;
                report.Note(string.Format(L.T("log.backup"), dest));
                return true;
            }
            catch (Exception ex)
            {
                report.Fail(L.T("log.backupFail") + " " + ex.Message, ex);
                Enabled = false;
                return false;
            }
        }

        /// <summary>Copies a WPS folder. Returns false when the copy did not succeed and the original must stay.</summary>
        public static bool CopyDirectory(string source, RepairReport report)
        {
            if (!Enabled || !Directory.Exists(source)) return true;
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) return true;
            if (!Prepare(report)) return false;
            string relative = Relative(source);
            string dest = Path.Combine(_root, Safe(Scope), relative);
            try
            {
                CopyTree(source, dest);
                report.Note("Copied " + source);
                return true;
            }
            catch (Exception ex)
            {
                report.Fail(source + ": " + ex.Message, ex);
                return false;
            }
        }

        public static bool CopyFile(string source, string relative, RepairReport report)
        {
            if (!Enabled || !File.Exists(source)) return true;
            if (!Prepare(report)) return false;
            string dest = Path.Combine(_root, Safe(Scope), relative);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(Long(source), Long(dest), true);
                return true;
            }
            catch (Exception ex)
            {
                report.Fail(source + ": " + ex.Message, ex);
                return false;
            }
        }

        /// <summary>Exports one registry key. Returns false when the key exists but could not be saved.</summary>
        public static bool ExportKey(string fullKey, string fileName, string view, RepairReport report)
        {
            if (!Enabled) return true;
            if (!Prepare(report)) return false;
            string dest = Path.Combine(_root, Safe(Scope), "registry", Safe(fileName) + ".reg");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                string args = "export \"" + fullKey + "\" \"" + dest + "\" /y";
                if (!string.IsNullOrEmpty(view)) args += " /reg:" + view;
                string reg = Path.Combine(Environment.SystemDirectory, "reg.exe");
                using (Process p = Process.Start(new ProcessStartInfo(reg, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }))
                {
                    if (p == null) throw new IOException("reg.exe");
                    p.StandardOutput.ReadToEnd();
                    string err = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(60000)) throw new IOException("reg.exe timeout");
                    if (p.ExitCode != 0 || !File.Exists(dest)) throw new IOException(err.Trim());
                }
                return true;
            }
            catch (Exception ex)
            {
                report.Fail(fullKey + ": " + ex.Message, ex);
                return false;
            }
        }

        static string Relative(string source)
        {
            if (!string.IsNullOrEmpty(ContentRoot))
            {
                string root = Path.GetFullPath(ContentRoot).TrimEnd('\\') + "\\";
                string full = Path.GetFullPath(source);
                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return full.Substring(root.Length);
            }
            string name = Path.GetFileName(source.TrimEnd('\\'));
            string parent = Path.GetFileName(Path.GetDirectoryName(source.TrimEnd('\\')) ?? "");
            string grand = "";
            string parentDir = Path.GetDirectoryName(source.TrimEnd('\\'));
            if (!string.IsNullOrEmpty(parentDir))
                grand = Path.GetFileName(Path.GetDirectoryName(parentDir) ?? "");
            if (string.IsNullOrEmpty(parent)) return name;
            if (string.IsNullOrEmpty(grand) || grand.IndexOf(':') >= 0) return Path.Combine(parent, name);
            return Path.Combine(grand, parent, name);
        }

        static void CopyTree(string source, string dest)
        {
            Directory.CreateDirectory(Long(dest));
            foreach (string file in Directory.GetFiles(source))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                File.Copy(Long(file), Long(Path.Combine(dest, Path.GetFileName(file))), true);
            }
            foreach (string sub in Directory.GetDirectories(source))
            {
                if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                CopyTree(sub, Path.Combine(dest, Path.GetFileName(sub)));
            }
        }

        public static string Safe(string name)
        {
            if (string.IsNullOrEmpty(name)) return "files";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace('\\', '_').Trim();
        }

        static string Long(string path)
        {
            if (path.StartsWith(@"\\?\")) return path;
            if (path.StartsWith(@"\\")) return @"\\?\UNC\" + path.Substring(2);
            return @"\\?\" + Path.GetFullPath(path);
        }
    }
}
