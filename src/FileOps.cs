using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace DesktopBar
{
    public static class FileOps
    {
        public static string UniqueDestPath(string destDir, string name, bool isDir)
        {
            string candidate = Path.Combine(destDir, name);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
            string stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
            string ext = isDir ? string.Empty : Path.GetExtension(name);
            int idx = 2;
            while (true)
            {
                string next = Path.Combine(destDir, string.Format("{0} ({1}){2}", stem, idx, ext));
                if (!File.Exists(next) && !Directory.Exists(next))
                {
                    return next;
                }
                idx++;
            }
        }

        public static bool IsSameOrDescendant(string srcPath, string destDir)
        {
            string srcFull = Path.GetFullPath(srcPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string dstFull = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(srcFull, dstFull, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string prefix = srcFull + Path.DirectorySeparatorChar;
            return dstFull.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool MoveToFolder(string srcPath, string destFolder, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(srcPath) || string.IsNullOrEmpty(destFolder))
            {
                error = "无效的路径";
                return false;
            }
            bool isDir = Directory.Exists(srcPath);
            bool isFile = !isDir && File.Exists(srcPath);
            if (!isDir && !isFile)
            {
                error = "源文件不存在";
                return false;
            }
            if (!Directory.Exists(destFolder))
            {
                error = "目标文件夹不存在";
                return false;
            }
            string parent = Path.GetDirectoryName(Path.GetFullPath(srcPath));
            if (!string.IsNullOrEmpty(parent) &&
                string.Equals(parent.TrimEnd('\\'), Path.GetFullPath(destFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (isDir && IsSameOrDescendant(srcPath, destFolder))
            {
                error = "不能将文件夹移动到自身或子文件夹中";
                return false;
            }

            string dst = UniqueDestPath(destFolder, Path.GetFileName(srcPath), isDir);
            try
            {
                if (isDir)
                {
                    try
                    {
                        Directory.Move(srcPath, dst);
                    }
                    catch (IOException)
                    {
                        FileSystem.MoveDirectory(srcPath, dst, UIOption.OnlyErrorDialogs);
                    }
                }
                else
                {
                    try
                    {
                        File.Move(srcPath, dst);
                    }
                    catch (IOException)
                    {
                        FileSystem.MoveFile(srcPath, dst, UIOption.OnlyErrorDialogs);
                    }
                }
                if (!string.IsNullOrEmpty(parent))
                {
                    ShellInterop.NotifyShellDirUpdated(parent);
                }
                ShellInterop.NotifyShellDirUpdated(destFolder);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool CopyOrMoveExternalDrop(string[] paths, string destDir, bool forceCopy, out string error)
        {
            error = null;
            if (paths == null || paths.Length == 0 || !Directory.Exists(destDir))
            {
                error = "无有效文件或目标目录";
                return false;
            }
            int ok = 0;
            foreach (string src in paths)
            {
                if (string.IsNullOrEmpty(src)) continue;
                bool isDir = Directory.Exists(src);
                bool isFile = !isDir && File.Exists(src);
                if (!isDir && !isFile) continue;

                string parent = Path.GetDirectoryName(Path.GetFullPath(src));
                if (!string.IsNullOrEmpty(parent) &&
                    string.Equals(parent.TrimEnd('\\'), Path.GetFullPath(destDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (isDir && IsSameOrDescendant(src, destDir)) continue;

                string dst = UniqueDestPath(destDir, Path.GetFileName(src), isDir);
                try
                {
                    if (forceCopy)
                    {
                        if (isDir) FileSystem.CopyDirectory(src, dst, UIOption.OnlyErrorDialogs);
                        else File.Copy(src, dst, false);
                    }
                    else
                    {
                        if (isDir) FileSystem.MoveDirectory(src, dst, UIOption.OnlyErrorDialogs);
                        else FileSystem.MoveFile(src, dst, UIOption.OnlyErrorDialogs);
                    }
                    ok++;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            }
            if (ok > 0)
            {
                ShellInterop.NotifyShellDirUpdated(destDir);
            }
            return ok > 0;
        }

        public static bool MoveToRecycleBin(string path, string allowedRoot, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(allowedRoot))
            {
                error = "无效的路径";
                return false;
            }
            string rootFull = Path.GetFullPath(allowedRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string targetFull = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string prefix = rootFull + Path.DirectorySeparatorChar;
            if (string.Equals(rootFull, targetFull, StringComparison.OrdinalIgnoreCase) ||
                !targetFull.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                error = "拒绝删除根目录之外的项目";
                return false;
            }
            try
            {
                if (Directory.Exists(targetFull))
                {
                    FileSystem.DeleteDirectory(targetFull, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                }
                else if (File.Exists(targetFull))
                {
                    FileSystem.DeleteFile(targetFull, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                }
                else
                {
                    return false;
                }
                ShellInterop.NotifyShellDirUpdated(rootFull);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool RenameItem(string srcPath, string newName, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(newName) || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                error = "文件名包含非法字符";
                return false;
            }
            string dir = Path.GetDirectoryName(srcPath);
            if (string.IsNullOrEmpty(dir))
            {
                error = "无效路径";
                return false;
            }
            string dst = Path.Combine(dir, newName.Trim());
            if (string.Equals(srcPath, dst, StringComparison.Ordinal))
            {
                return true;
            }
            bool caseOnly = string.Equals(srcPath, dst, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && (File.Exists(dst) || Directory.Exists(dst)))
            {
                error = "目标名称已存在";
                return false;
            }
            try
            {
                if (Directory.Exists(srcPath))
                {
                    if (caseOnly)
                    {
                        string tmp = Path.Combine(dir, ".rename_" + Guid.NewGuid().ToString("N"));
                        Directory.Move(srcPath, tmp);
                        Directory.Move(tmp, dst);
                    }
                    else
                    {
                        Directory.Move(srcPath, dst);
                    }
                }
                else if (File.Exists(srcPath))
                {
                    File.Move(srcPath, dst);
                }
                else { error = "文件不存在"; return false; }
                ShellInterop.NotifyShellDirUpdated(dir);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void OpenItem(string path)
        {
            ProcessStartInfo psi = new ProcessStartInfo(path);
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        public static void RevealInExplorer(string path)
        {
            ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", string.Format("/select,\"{0}\"", path));
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        public static void CopyFilesToClipboard(string[] paths)
        {
            StringCollection col = new StringCollection();
            foreach (string p in paths)
            {
                if (!string.IsNullOrEmpty(p)) col.Add(p);
            }
            if (col.Count > 0)
            {
                Clipboard.SetFileDropList(col);
            }
        }
    }
}
