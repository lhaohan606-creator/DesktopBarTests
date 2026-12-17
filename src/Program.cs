using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopBar
{
    public class BarManager : IDisposable
    {
        private readonly string _baseDir;
        private readonly string _settingsPath;
        private readonly string _desktopDir;
        private readonly string _logPath;
        private readonly int _ownPid;

        private BarConfig _cfg;
        private List<DesktopEntry> _items = new List<DesktopEntry>();
        private readonly List<BarForm> _forms = new List<BarForm>();
        private readonly Dictionary<string, Bitmap> _iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly DesktopWatcher _watcher;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly Control _uiMarshal;
        private SettingsForm _settingsForm;

        public BarManager(string baseDir)
        {
            _baseDir = baseDir;
            _settingsPath = Path.Combine(baseDir, "settings.json");
            _logPath = Path.Combine(baseDir, "logs", "desktopbar.log");
            _desktopDir = DesktopModel.GetDesktopDirectory();
            _ownPid = Process.GetCurrentProcess().Id;

            _uiMarshal = new Control();
            _uiMarshal.CreateControl();

            _cfg = BarConfig.Load(_settingsPath);
            if (!File.Exists(_settingsPath))
            {
                _cfg.Save(_settingsPath);
            }

            _watcher = new DesktopWatcher(_desktopDir);
            _watcher.ItemsChanged += OnDesktopChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = SystemIcons.Application;
            _trayIcon.Text = "DesktopBar（桌面顶部工具栏）";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { OpenSettings(); };

            _trayMenu = new ContextMenuStrip();
            _trayMenu.Items.Add("设置...", null, delegate { OpenSettings(); });
            _trayMenu.Items.Add("刷新图标", null, delegate { RefreshAll(); });
            _trayMenu.Items.Add("打开桌面文件夹", null, delegate { try { FileOps.OpenItem(_desktopDir); } catch { } });
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add("退出", null, delegate { ExitApplication(); });
            _trayIcon.ContextMenuStrip = _trayMenu;

            CloseLegacyLinkbarIfAny();
            RebuildFormsAndRefresh();
            Log(string.Format("DesktopBar started (pid={0}, desktop={1}, items={2}, screens={3})", _ownPid, _desktopDir, _items.Count, Screen.AllScreens.Length));
        }

        private void CloseLegacyLinkbarIfAny()
        {
            try
            {
                int closed = ShellInterop.CloseProcessWindowsByName("Linkbar64");
                closed += ShellInterop.CloseProcessWindowsByName("Linkbar");
                if (closed > 0)
                {
                    Log(string.Format("Closed legacy Linkbar window(s): {0}", closed));
                }
            }
            catch { }
        }

        public void Log(string message)
        {
            try
            {
                string dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string line = string.Format("{0:yyyy-MM-dd HH:mm:ss} {1}{2}", DateTime.Now, message, Environment.NewLine);
                File.AppendAllText(_logPath, line, new UTF8Encoding(false));
            }
            catch { }
        }

        private Bitmap GetCachedIcon(string path, int size)
        {
            string key = string.Format("{0}|{1}", path, size);
            Bitmap bmp;
            if (_iconCache.TryGetValue(key, out bmp)) return bmp;
            bmp = ShellInterop.GetCrispIconBitmap(path, size);
            _iconCache[key] = bmp;
            return bmp;
        }

        private void ClearIconCache()
        {
            foreach (Bitmap b in _iconCache.Values) b.Dispose();
            _iconCache.Clear();
        }

        private void OnDesktopChanged(object sender, EventArgs e)
        {
            if (_uiMarshal.IsDisposed) return;
            try
            {
                _uiMarshal.BeginInvoke((MethodInvoker)delegate { RefreshAll(); });
            }
            catch { }
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            if (_uiMarshal.IsDisposed) return;
            try
            {
                _uiMarshal.BeginInvoke((MethodInvoker)delegate
                {
                    RebuildFormsAndRefresh();
                    Log(string.Format("DisplaySettingsChanged -> {0} screen(s)", Screen.AllScreens.Length));
                });
            }
            catch { }
        }

        private void RebuildFormsAndRefresh()
        {
            foreach (BarForm f in _forms)
            {
                f.Close();
                f.Dispose();
            }
            _forms.Clear();

            _items = DesktopModel.ScanAndOrder(_desktopDir, _cfg);
            foreach (Screen scr in Screen.AllScreens)
            {
                BarForm form = new BarForm(
                    scr,
                    _cfg,
                    _desktopDir,
                    delegate { return _items; },
                    GetCachedIcon,
                    SaveCustomOrder,
                    RefreshAll,
                    OpenSettings,
                    ExitApplication,
                    _ownPid,
                    Log);
                form.Show();
                form.UpdateData(scr, _cfg, _items);
                _forms.Add(form);
                Log(string.Format("Screen {0} bounds={1} workArea={2}", scr.DeviceName, scr.Bounds, scr.WorkingArea));
            }
        }

        private void RefreshAll()
        {
            ClearIconCache();
            _items = DesktopModel.ScanAndOrder(_desktopDir, _cfg);
            Screen[] screens = Screen.AllScreens;
            if (screens.Length != _forms.Count)
            {
                RebuildFormsAndRefresh();
                return;
            }
            for (int i = 0; i < _forms.Count; i++)
            {
                _forms[i].UpdateData(screens[i], _cfg, _items);
            }
        }

        private void SaveCustomOrder(List<string> newOrder)
        {
            _cfg.CustomOrder = newOrder;
            _cfg.Save(_settingsPath);
            RefreshAll();
        }

        private void ApplySettings(BarConfig updated)
        {
            List<string> oldOrder = _cfg.CustomOrder;
            _cfg = updated;
            if ((_cfg.CustomOrder == null || _cfg.CustomOrder.Count == 0) && oldOrder != null)
            {
                _cfg.CustomOrder = new List<string>(oldOrder);
            }
            _cfg.Save(_settingsPath);
            RefreshAll();
            Log(string.Format("Settings updated: IconSize={0}, AutoHide={1}, CornerRightGap={2}", _cfg.IconSize, _cfg.AutoHide, _cfg.CornerRightGap));
        }

        private void OpenSettings()
        {
            try
            {
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.WindowState = FormWindowState.Normal;
                    _settingsForm.Show();
                    _settingsForm.BringToFront();
                    _settingsForm.Activate();
                    ShellInterop.ForceForeground(_settingsForm.Handle);
                    return;
                }
                _settingsForm = new SettingsForm(_cfg, ApplySettings);
                _settingsForm.Show();
                _settingsForm.WindowState = FormWindowState.Normal;
                _settingsForm.BringToFront();
                _settingsForm.Activate();
                ShellInterop.ForceForeground(_settingsForm.Handle);
                Log("Opened SettingsForm");
            }
            catch (Exception ex)
            {
                Log("OpenSettings error: " + ex.ToString());
                MessageBox.Show(ex.Message, "打开设置失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExitApplication()
        {
            Application.ExitThread();
        }

        public void Dispose()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            _watcher.Dispose();
            foreach (BarForm f in _forms)
            {
                f.Close();
                f.Dispose();
            }
            _forms.Clear();
            ClearIconCache();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayMenu.Dispose();
            _uiMarshal.Dispose();
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            ShellInterop.EnablePerMonitorDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\DesktopBarSingletonMutex_v1", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                using (BarManager manager = new BarManager(baseDir))
                {
                    Application.ThreadException += delegate(object s, ThreadExceptionEventArgs ev)
                    {
                        manager.Log("UI ThreadException: " + ev.Exception.ToString());
                    };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ev)
                    {
                        manager.Log("UnhandledException: " + Convert.ToString(ev.ExceptionObject));
                    };
                    Application.Run();
                }
            }
        }
    }
}
