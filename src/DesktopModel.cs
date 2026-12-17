using System;
using System.Collections.Generic;
using System.IO;

namespace DesktopBar
{
    public class DesktopEntry
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string DisplayName { get; set; }
        public string Extension { get; set; }
        public long SizeBytes { get; set; }
        public DateTime LastWriteTime { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsShortcut { get; set; }
    }

    public class HoverDetailInfo
    {
        public string Title { get; set; }
        public string SummaryLine { get; set; }
        public string ModifiedLine { get; set; }
    }

    public static class DesktopModel
    {
        private static readonly HashSet<string> ShortcutExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".lnk", ".url", ".website"
        };

        private static readonly HashSet<string> IgnoredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "desktop.ini", "thumbs.db"
        };

        private static readonly HashSet<string> IgnoredExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".tmp", ".crdownload", ".part", ".partial", ".download"
        };

        public static string GetDesktopDirectory()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        public static bool IsIgnoredEntry(FileSystemInfo info)
        {
            if (info == null) return true;
            string name = info.Name;
            if (string.IsNullOrEmpty(name)) return true;
            if (IgnoredNames.Contains(name)) return true;
            string lower = name.ToLowerInvariant();
            if (lower.StartsWith("~$") || lower.StartsWith("~wrl") || lower.StartsWith(".~"))
            {
                return true;
            }
            if (!(info is DirectoryInfo) && IgnoredExts.Contains(info.Extension))
            {
                return true;
            }
            FileAttributes attrs = info.Attributes;
            if ((attrs & FileAttributes.Hidden) != 0 ||
                (attrs & FileAttributes.System) != 0 ||
                (attrs & FileAttributes.Temporary) != 0)
            {
                return true;
            }
            return false;
        }

        public static List<DesktopEntry> ScanAndOrder(string desktopDir, BarConfig cfg)
        {
            List<DesktopEntry> scanned = new List<DesktopEntry>();
            if (string.IsNullOrEmpty(desktopDir) || !Directory.Exists(desktopDir))
            {
                return scanned;
            }

            DirectoryInfo dirInfo = new DirectoryInfo(desktopDir);
            FileSystemInfo[] entries;
            try
            {
                entries = dirInfo.GetFileSystemInfos();
            }
            catch (IOException)
            {
                return scanned;
            }
            catch (UnauthorizedAccessException)
            {
                return scanned;
            }

            foreach (FileSystemInfo fsi in entries)
            {
                if (IsIgnoredEntry(fsi)) continue;
                bool isDir = (fsi is DirectoryInfo);
                bool isShortcut = !isDir && ShortcutExts.Contains(fsi.Extension);
                string disp = isShortcut ? Path.GetFileNameWithoutExtension(fsi.Name) : fsi.Name;
                if (string.IsNullOrEmpty(disp)) disp = fsi.Name;

                DesktopEntry entry = new DesktopEntry();
                entry.Name = fsi.Name;
                entry.FullPath = fsi.FullName;
                entry.DisplayName = disp;
                entry.Extension = isDir ? string.Empty : (fsi.Extension ?? string.Empty);
                entry.IsDirectory = isDir;
                entry.IsShortcut = isShortcut;
                entry.SizeBytes = -1;
                if (!isDir)
                {
                    try { entry.SizeBytes = ((FileInfo)fsi).Length; }
                    catch { entry.SizeBytes = -1; }
                }
                try { entry.LastWriteTime = fsi.LastWriteTime; }
                catch { entry.LastWriteTime = DateTime.MinValue; }
                scanned.Add(entry);
            }

            if (cfg != null && cfg.SortAlphabetically)
            {
                scanned.Sort(CompareEntriesAlpha);
                return scanned;
            }

            if (cfg == null || cfg.CustomOrder == null || cfg.CustomOrder.Count == 0)
            {
                scanned.Sort(CompareEntriesAlpha);
                return scanned;
            }

            Dictionary<string, DesktopEntry> byName = new Dictionary<string, DesktopEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (DesktopEntry e in scanned)
            {
                byName[e.Name] = e;
            }

            List<DesktopEntry> ordered = new List<DesktopEntry>();
            HashSet<string> placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string savedName in cfg.CustomOrder)
            {
                DesktopEntry match;
                if (!string.IsNullOrEmpty(savedName) && byName.TryGetValue(savedName, out match) && !placed.Contains(savedName))
                {
                    ordered.Add(match);
                    placed.Add(savedName);
                }
            }

            List<DesktopEntry> remaining = new List<DesktopEntry>();
            foreach (DesktopEntry e in scanned)
            {
                if (!placed.Contains(e.Name))
                {
                    remaining.Add(e);
                }
            }
            remaining.Sort(CompareEntriesAlpha);
            ordered.AddRange(remaining);
            return ordered;
        }

        private static int CompareEntriesAlpha(DesktopEntry a, DesktopEntry b)
        {
            if (a.IsDirectory != b.IsDirectory)
            {
                return a.IsDirectory ? -1 : 1;
            }
            return StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        }

        public static string FormatFileSize(long bytes)
        {
            if (bytes < 0) return string.Empty;
            if (bytes < 1024L) return string.Format("{0} B", bytes);
            if (bytes < 1024L * 1024L) return string.Format("{0:F1} KB", bytes / 1024.0);
            if (bytes < 1024L * 1024L * 1024L) return string.Format("{0:F1} MB", bytes / (1024.0 * 1024.0));
            return string.Format("{0:F2} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }

        public static string GetFriendlyTypeName(DesktopEntry entry)
        {
            if (entry == null) return "文件";
            if (entry.IsDirectory) return "文件夹";
            if (entry.IsShortcut) return "快捷方式";
            string ext = (entry.Extension ?? Path.GetExtension(entry.Name ?? string.Empty) ?? string.Empty).ToLowerInvariant();
            if (ext == ".doc" || ext == ".docx" || ext == ".wps") return "Word 文档";
            if (ext == ".xls" || ext == ".xlsx" || ext == ".csv") return "Excel 表格";
            if (ext == ".ppt" || ext == ".pptx") return "PowerPoint 演示文稿";
            if (ext == ".pdf") return "PDF 文档";
            if (ext == ".txt" || ext == ".md" || ext == ".log") return "文本文档";
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" || ext == ".bmp" || ext == ".webp" || ext == ".svg") return "图片";
            if (ext == ".mp4" || ext == ".mkv" || ext == ".avi" || ext == ".mov" || ext == ".wmv") return "视频";
            if (ext == ".mp3" || ext == ".wav" || ext == ".flac" || ext == ".aac" || ext == ".m4a") return "音频";
            if (ext == ".zip" || ext == ".rar" || ext == ".7z" || ext == ".tar" || ext == ".gz") return "压缩包";
            if (ext == ".exe" || ext == ".msi" || ext == ".bat" || ext == ".cmd") return "应用程序";
            if (ext.Length > 1) return ext.Substring(1).ToUpperInvariant() + " 文件";
            return "文件";
        }

        public static HoverDetailInfo BuildHoverDetails(DesktopEntry entry)
        {
            HoverDetailInfo info = new HoverDetailInfo();
            if (entry == null)
            {
                info.Title = string.Empty;
                info.SummaryLine = string.Empty;
                info.ModifiedLine = string.Empty;
                return info;
            }

            info.Title = string.IsNullOrEmpty(entry.DisplayName) ? (entry.Name ?? string.Empty) : entry.DisplayName;
            string typeName = GetFriendlyTypeName(entry);

            if (entry.IsDirectory)
            {
                string countText = string.Empty;
                if (!string.IsNullOrEmpty(entry.FullPath) && Directory.Exists(entry.FullPath))
                {
                    try
                    {
                        int count = 0;
                        bool overflow = false;
                        foreach (string child in Directory.EnumerateFileSystemEntries(entry.FullPath))
                        {
                            count++;
                            if (count > 100)
                            {
                                overflow = true;
                                break;
                            }
                        }
                        if (count == 0) countText = "空文件夹";
                        else if (overflow) countText = "含 100+ 项";
                        else countText = string.Format("含 {0} 项", count);
                    }
                    catch { }
                }
                info.SummaryLine = string.IsNullOrEmpty(countText) ? typeName : (typeName + "  \u00B7  " + countText);
            }
            else
            {
                string sizeText = FormatFileSize(entry.SizeBytes);
                info.SummaryLine = string.IsNullOrEmpty(sizeText) ? typeName : (typeName + "  \u00B7  " + sizeText);
            }

            if (entry.LastWriteTime > new DateTime(1990, 1, 1))
            {
                info.ModifiedLine = "修改时间：" + entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
            }
            else
            {
                info.ModifiedLine = string.Empty;
            }
            return info;
        }
    }

    public class DesktopWatcher : IDisposable
    {
        private readonly FileSystemWatcher _watcher;
        private readonly System.Threading.Timer _debounce;
        private readonly object _gate = new object();
        private bool _disposed;

        public event EventHandler ItemsChanged;

        public DesktopWatcher(string desktopDir)
        {
            _debounce = new System.Threading.Timer(OnTimerFired, null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            _watcher = new FileSystemWatcher(desktopDir);
            _watcher.IncludeSubdirectories = false;
            _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes;
            _watcher.Created += OnFsEvent;
            _watcher.Deleted += OnFsEvent;
            _watcher.Renamed += OnFsRenamed;
            _watcher.Changed += OnFsEvent;
            _watcher.EnableRaisingEvents = true;
        }

        private void OnFsEvent(object sender, FileSystemEventArgs e)
        {
            ScheduleNotify();
        }

        private void OnFsRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleNotify();
        }

        private void ScheduleNotify()
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    _debounce.Change(150, System.Threading.Timeout.Infinite);
                }
            }
        }

        private void OnTimerFired(object state)
        {
            EventHandler handler = ItemsChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _debounce.Dispose();
            }
        }
    }
}
