using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace StageManager
{
    // ── Win32 interop ─────────────────────────────────────────────────────────
    public static class Win32
    {
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")] public static extern long GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr phThumbnailId);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr hThumbnailId);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr hThumbnailId, ref DWM_THUMBNAIL_PROPERTIES ptnProperties);
        [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr hThumbnailId, out SIZE pSize);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential)]
        public struct DWM_THUMBNAIL_PROPERTIES
        {
            public int dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            public bool fVisible;
            public bool fSourceClientAreaOnly;
        }

        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_APPWINDOW = 0x00040000L;
        public const int SW_RESTORE = 9;
        public const int DWMWA_CLOAKED = 14;
        public const int DWM_TNP_RECTDESTINATION = 0x00000001;
        public const int DWM_TNP_VISIBLE = 0x00000008;
        public const int DWM_TNP_OPACITY = 0x00000004;
        public const int DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

        public static bool IsAppWindow(IntPtr hWnd)
        {
            if (!IsWindowVisible(hWnd)) return false;
            int len = GetWindowTextLength(hWnd);
            if (len == 0) return false;
            long exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;
            DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int));
            if (cloaked != 0) return false;
            return true;
        }

        public static string GetWindowTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len == 0) return "";
            var sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static BitmapSource? CaptureWindow(IntPtr hWnd)
        {
            try
            {
                GetWindowRect(hWnd, out RECT rect);
                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (width <= 0 || height <= 0) return null;

                using var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using var g = Graphics.FromImage(bmp);
                IntPtr hdc = g.GetHdc();
                PrintWindow(hWnd, hdc, 2);
                g.ReleaseHdc(hdc);

                var hBitmap = bmp.GetHbitmap();
                try
                {
                    return Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                }
                finally { DeleteObject(hBitmap); }
            }
            catch { return null; }
        }
    }

    // ── Data models ───────────────────────────────────────────────────────────
    public class AppWindow
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; } = "";
        public BitmapSource? Thumbnail { get; set; }
    }

    public class AppGroup : System.ComponentModel.INotifyPropertyChanged
    {
        public string AppName { get; set; } = "";
        public string ExePath { get; set; } = "";
        private ObservableCollection<AppWindow> _windows = new();
        public ObservableCollection<AppWindow> Windows 
        { 
            get => _windows;
            set 
            { 
                _windows = value;
                _windows.CollectionChanged += (s, e) => OnPropertyChanged(nameof(WindowCount));
                OnPropertyChanged(nameof(WindowCount));
            }
        }
        public int WindowCount => _windows.Count;
        
        private BitmapSource? _icon;
        public BitmapSource? Icon
        {
            get => _icon;
            set { _icon = value; OnPropertyChanged(nameof(Icon)); }
        }

        private BitmapSource? _preview;
        public BitmapSource? Preview
        {
            get => _preview;
            set { _preview = value; OnPropertyChanged(nameof(Preview)); }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

        public void FocusGroup()
        {
            foreach (var w in Windows)
            {
                Win32.ShowWindow(w.Handle, Win32.SW_RESTORE);
            }
            if (Windows.Count > 0)
                Win32.SetForegroundWindow(Windows[0].Handle);
        }

        public static BitmapSource? GetIcon(string exePath)
        {
            try
            {
                var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (icon == null) return null;
                var bmp = icon.ToBitmap();
                var hBitmap = bmp.GetHbitmap();
                try
                {
                    return Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                }
                finally { Win32.DeleteObject(hBitmap); }
            }
            catch { return null; }
        }
    }

    // ── Window enumerator ─────────────────────────────────────────────────────
    public static class WindowEnumerator
    {
        public static List<AppGroup> GetAppGroups(IntPtr excludeHandle)
        {
            var groups = new Dictionary<string, AppGroup>();

            Win32.EnumWindows((hWnd, _) =>
            {
                if (hWnd == excludeHandle) return true;
                if (!Win32.IsAppWindow(hWnd)) return true;

                string title = Win32.GetWindowTitle(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;

                Win32.GetWindowThreadProcessId(hWnd, out uint pid);
                string exePath = "";
                string appName = "Unknown";
                try
                {
                    var proc = Process.GetProcessById((int)pid);
                    exePath = proc.MainModule?.FileName ?? "";
                    appName = proc.ProcessName;
                }
                catch { return true; }

                if (!groups.TryGetValue(appName, out var group))
                {
                    group = new AppGroup
                    {
                        AppName = appName,
                        ExePath = exePath,
                        Icon = AppGroup.GetIcon(exePath)
                    };
                    groups[appName] = group;
                }

                var thumb = Win32.CaptureWindow(hWnd);
                group.Windows.Add(new AppWindow { Handle = hWnd, Title = title, Thumbnail = thumb });
                if (group.Preview == null && thumb != null)
                    group.Preview = thumb;

                return true;
            }, IntPtr.Zero);

            return groups.Values.Where(g => g.Windows.Count > 0).ToList();
        }
    }
}


