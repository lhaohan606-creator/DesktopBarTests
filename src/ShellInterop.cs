using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DesktopBar
{
    public static class ShellInterop
    {
        private const uint SHGFI_SYSICONINDEX = 0x00004000;
        private const uint SHGFI_LARGEICON = 0x00000000;
        private const int SHIL_EXTRALARGE = 2;
        private const int SHIL_JUMBO = 4;
        private const int ILD_TRANSPARENT = 0x00000001;
        private const uint DROPEFFECT_COPY = 1;
        private const uint DROPEFFECT_MOVE = 2;
        private const uint DROPEFFECT_LINK = 4;
        private const int GWL_STYLE = -16;
        private const long WS_CAPTION = 0x00C00000L;
        private const long WS_THICKFRAME = 0x00040000L;
        private const uint SHCNE_UPDATEDIR = 0x00001000;
        private const uint SHCNF_PATHW = 0x0005;
        private const uint WM_CLOSE = 0x0010;
        private const uint SEE_MASK_INVOKEIDLIST = 0x0000000C;
        private const int SW_SHOW = 5;
        private const uint DI_NORMAL = 0x0003;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int ULW_ALPHA = 0x02;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private static readonly Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
        private static readonly Guid BHID_DataObject = new Guid("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4");
        private static readonly Guid IID_IDataObject = new Guid("0000010E-0000-0000-C000-000000000046");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFOW
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHELLEXECUTEINFOW
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb;
            public string lpFile;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }

        [ComImport]
        [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            int SetOverlayImage(int iImage, int iOverlay);
            int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            int Draw(IntPtr pimldp);
            int Remove(int i);
            int GetIcon(int i, int flags, out IntPtr picon);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BindToHandlerDelegate(
            IntPtr thisPtr,
            IntPtr pbc,
            ref Guid bhid,
            ref Guid riid,
            out IntPtr ppv);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint ReleaseDelegate(IntPtr thisPtr);

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyWidth, uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd,
            IntPtr hdcDst,
            ref POINT pptDst,
            ref SIZE psize,
            IntPtr hdcSrc,
            ref POINT pprSrc,
            int crKey,
            ref BLENDFUNCTION pblend,
            int dwFlags);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, ref SHFILEINFOW psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

        [DllImport("shell32.dll")]
        private static extern int SHCreateShellItemArrayFromIDLists(uint cidl, IntPtr[] rgpidl, out IntPtr ppsiItemArray);

        [DllImport("shell32.dll")]
        private static extern int SHDoDragDrop(IntPtr hwnd, IntPtr pdtobj, IntPtr pdsrc, uint dwEffect, out uint pdwEffect);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, string dwItem1, IntPtr dwItem2);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool ShellExecuteExW(ref SHELLEXECUTEINFOW lpExecInfo);

        public static void EnablePerMonitorDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext((IntPtr)(-4))) return;
            }
            catch { }
            try
            {
                SetProcessDPIAware();
            }
            catch { }
        }

        public static float GetMonitorDpiScale(Screen screen)
        {
            try
            {
                POINT pt = new POINT();
                pt.X = screen.Bounds.Left + screen.Bounds.Width / 2;
                pt.Y = screen.Bounds.Top + screen.Bounds.Height / 2;
                IntPtr hmon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                uint dx, dy;
                if (hmon != IntPtr.Zero && GetDpiForMonitor(hmon, MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dx >= 96)
                {
                    return (float)dx / 96.0f;
                }
            }
            catch { }
            return 1.0f;
        }

        public static void SetTopMostNoActivate(IntPtr hwnd, int x, int y, int w, int h)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        public static void EnsureTopMostNoActivate(IntPtr hwnd)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        public static void ForceForeground(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try { AllowSetForegroundWindow(-1); }
            catch { }
            SetForegroundWindow(hwnd);
        }

        public static bool UpdateLayeredForm(IntPtr hwnd, Bitmap premulBitmap, int x, int y)
        {
            return UpdateLayeredForm(hwnd, premulBitmap, x, y, 255);
        }

        public static bool UpdateLayeredForm(IntPtr hwnd, Bitmap premulBitmap, int x, int y, byte masterAlpha)
        {
            if (hwnd == IntPtr.Zero || premulBitmap == null) return false;
            IntPtr screenDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                hBitmap = premulBitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                SIZE size = new SIZE();
                size.cx = premulBitmap.Width;
                size.cy = premulBitmap.Height;
                POINT dstPt = new POINT();
                dstPt.X = x;
                dstPt.Y = y;
                POINT srcPt = new POINT();
                srcPt.X = 0;
                srcPt.Y = 0;
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = masterAlpha;
                blend.AlphaFormat = AC_SRC_ALPHA;

                return UpdateLayeredWindow(hwnd, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public static Bitmap GetCrispIconBitmap(string path, int desiredSize)
        {
            IntPtr hIcon = IntPtr.Zero;
            IImageList imageList = null;
            try
            {
                SHFILEINFOW shfi = new SHFILEINFOW();
                IntPtr res = SHGetFileInfoW(path, 0, ref shfi, (uint)Marshal.SizeOf(typeof(SHFILEINFOW)), SHGFI_SYSICONINDEX | SHGFI_LARGEICON);
                if (res != IntPtr.Zero)
                {
                    int listId = desiredSize > 48 ? SHIL_JUMBO : SHIL_EXTRALARGE;
                    Guid iid = IID_IImageList;
                    if (SHGetImageList(listId, ref iid, out imageList) == 0 && imageList != null)
                    {
                        if (imageList.GetIcon(shfi.iIcon, ILD_TRANSPARENT, out hIcon) == 0 && hIcon != IntPtr.Zero)
                        {
                            Bitmap bmp = new Bitmap(desiredSize, desiredSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                IntPtr hdc = g.GetHdc();
                                try
                                {
                                    DrawIconEx(hdc, 0, 0, hIcon, desiredSize, desiredSize, 0, IntPtr.Zero, DI_NORMAL);
                                }
                                finally
                                {
                                    g.ReleaseHdc(hdc);
                                }
                            }
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (hIcon != IntPtr.Zero) DestroyIcon(hIcon);
                if (imageList != null) Marshal.ReleaseComObject(imageList);
            }

            try
            {
                using (Icon fallback = Icon.ExtractAssociatedIcon(path))
                {
                    if (fallback != null) return fallback.ToBitmap();
                }
            }
            catch { }
            return SystemIcons.Application.ToBitmap();
        }

        public static bool CreateShellDataObject(string[] paths, out IntPtr dataObj, out IntPtr[] pidls)
        {
            dataObj = IntPtr.Zero;
            List<IntPtr> list = new List<IntPtr>();
            IntPtr arrPtr = IntPtr.Zero;
            try
            {
                foreach (string p in paths)
                {
                    IntPtr pidl;
                    uint sfgao;
                    if (SHParseDisplayName(p, IntPtr.Zero, out pidl, 0, out sfgao) != 0 || pidl == IntPtr.Zero)
                    {
                        throw new InvalidOperationException("SHParseDisplayName failed");
                    }
                    list.Add(pidl);
                }
                IntPtr[] arr = list.ToArray();
                if (SHCreateShellItemArrayFromIDLists((uint)arr.Length, arr, out arrPtr) != 0 || arrPtr == IntPtr.Zero)
                {
                    throw new InvalidOperationException("SHCreateShellItemArrayFromIDLists failed");
                }
                IntPtr vtable = Marshal.ReadIntPtr(arrPtr);
                IntPtr bindPtr = Marshal.ReadIntPtr(vtable, 3 * IntPtr.Size);
                BindToHandlerDelegate bindFn = (BindToHandlerDelegate)Marshal.GetDelegateForFunctionPointer(bindPtr, typeof(BindToHandlerDelegate));
                Guid bhid = BHID_DataObject;
                Guid iid = IID_IDataObject;
                if (bindFn(arrPtr, IntPtr.Zero, ref bhid, ref iid, out dataObj) != 0 || dataObj == IntPtr.Zero)
                {
                    throw new InvalidOperationException("BindToHandler failed");
                }
                pidls = arr;
                return true;
            }
            catch
            {
                ReleaseComPointer(dataObj);
                dataObj = IntPtr.Zero;
                foreach (IntPtr pidl in list)
                {
                    if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                }
                pidls = new IntPtr[0];
                return false;
            }
            finally
            {
                ReleaseComPointer(arrPtr);
            }
        }

        public static void ReleaseComPointer(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return;
            IntPtr vtable = Marshal.ReadIntPtr(ptr);
            IntPtr relPtr = Marshal.ReadIntPtr(vtable, 2 * IntPtr.Size);
            ReleaseDelegate relFn = (ReleaseDelegate)Marshal.GetDelegateForFunctionPointer(relPtr, typeof(ReleaseDelegate));
            relFn(ptr);
        }

        public static uint DoNativeShellDrag(IntPtr hwnd, string[] paths)
        {
            if (paths == null || paths.Length == 0) return 0;
            IntPtr dataObj;
            IntPtr[] pidls;
            if (!CreateShellDataObject(paths, out dataObj, out pidls))
            {
                return 0;
            }
            try
            {
                uint effect = 0;
                SHDoDragDrop(hwnd, dataObj, IntPtr.Zero, DROPEFFECT_COPY | DROPEFFECT_MOVE | DROPEFFECT_LINK, out effect);
                return effect;
            }
            finally
            {
                ReleaseComPointer(dataObj);
                foreach (IntPtr pidl in pidls)
                {
                    if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                }
            }
        }

        public static bool IsMonitorInTrueFullscreen(Screen screen, int ownPid)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || IsIconic(fg)) return false;

            uint fgPid;
            GetWindowThreadProcessId(fg, out fgPid);
            if ((int)fgPid == ownPid) return false;

            POINT pt = new POINT();
            pt.X = screen.Bounds.Left + screen.Bounds.Width / 2;
            pt.Y = screen.Bounds.Top + screen.Bounds.Height / 2;
            IntPtr scrHmon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
            IntPtr fgHmon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            if (scrHmon != IntPtr.Zero && fgHmon != scrHmon) return false;

            StringBuilder sb = new StringBuilder(64);
            GetClassNameW(fg, sb, 64);
            string cls = sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
            {
                return false;
            }

            RECT rc;
            if (!GetWindowRect(fg, out rc)) return false;
            Rectangle b = screen.Bounds;
            bool covers = rc.Left <= b.Left && rc.Top <= b.Top && rc.Right >= b.Right && rc.Bottom >= b.Bottom;
            if (!covers) return false;

            long style = GetWindowLongPtr64(fg, GWL_STYLE).ToInt64();
            return (style & (WS_CAPTION | WS_THICKFRAME)) == 0;
        }

        public static void NotifyShellDirUpdated(string dirPath)
        {
            if (!string.IsNullOrEmpty(dirPath))
            {
                SHChangeNotify(SHCNE_UPDATEDIR, SHCNF_PATHW, dirPath, IntPtr.Zero);
            }
        }

        public static void ShowFileProperties(IntPtr hwnd, string path)
        {
            SHELLEXECUTEINFOW sei = new SHELLEXECUTEINFOW();
            sei.cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFOW));
            sei.fMask = SEE_MASK_INVOKEIDLIST;
            sei.hwnd = hwnd;
            sei.lpVerb = "properties";
            sei.lpFile = path;
            sei.nShow = SW_SHOW;
            ShellExecuteExW(ref sei);
        }

        public static int CloseProcessWindowsByName(string procName)
        {
            HashSet<uint> targetPids = new HashSet<uint>();
            foreach (Process p in Process.GetProcessesByName(procName))
            {
                try { targetPids.Add((uint)p.Id); }
                catch { }
                finally { p.Dispose(); }
            }
            if (targetPids.Count == 0) return 0;

            int closed = 0;
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hwnd)) return true;
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (targetPids.Contains(pid))
                {
                    PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    closed++;
                }
                return true;
            }, IntPtr.Zero);
            return closed;
        }
    }
}
