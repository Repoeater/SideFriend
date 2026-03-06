using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace StageManager
{
    public partial class MainWindow : Window
    {
        private ObservableCollection<AppGroup> _groups = new();
        private DispatcherTimer _refreshTimer = new();
        private DispatcherTimer _hideTimer = new();
        private WinForms.NotifyIcon _trayIcon = new();
        private bool _pinned = false;
        private bool _visible = false;
        private IntPtr _mouseHook = IntPtr.Zero;
        private HookProc? _hookProc;

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string? lpModuleName);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT
        {
            public int x, y;
            public uint mouseData, flags, time;
            public IntPtr dwExtraInfo;
        }

        public MainWindow()
        {
            InitializeComponent();
            DataContext = _groups;

            var screen = WinForms.Screen.PrimaryScreen!.WorkingArea;
            this.Top = screen.Top;
            this.Height = screen.Height;
            this.Left = 0;
            this.Width = 168;

                        _refreshTimer.Interval = TimeSpan.FromSeconds(4);
            _refreshTimer.Tick += (s, e) => RefreshGroups();
            _refreshTimer.Start();

            _hideTimer.Interval = TimeSpan.FromMilliseconds(600);
            _hideTimer.Tick += (s, e) => { _hideTimer.Stop(); HideSidebar(); };

            SetupTrayIcon();
            RefreshGroups();
            InstallMouseHook();

            // Start hidden
            var transform = new TranslateTransform(-152, 0);
            SidebarBorder.RenderTransform = transform;
            _visible = false;
        }

        void InstallMouseHook()
        {
            _hookProc = MouseHookCallback;
            var module = System.Diagnostics.Process.GetCurrentProcess().MainModule!;
            _mouseHook = SetWindowsHookEx(14, _hookProc, GetModuleHandle(module.ModuleName), 0);
        }

        IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                int x = info.x;
                Dispatcher.InvokeAsync(() =>
                {
                    if (!_visible && x <= 5)
                    {
                        _hideTimer.Stop();
                        ShowSidebar();
                    }
                    else if (_visible && !_pinned && x > 175)
                    {
                        _hideTimer.Stop();
                        HideSidebar();
                    }
                });
            }
            return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private bool IsDarkMode()
        {
            try
            {
                var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                var val = key?.GetValue("AppsUseLightTheme");
                return val is int i && i == 0;
            }
            catch { return true; }
        }

        private void ApplyTheme()
        {
            bool dark = IsDarkMode();
            SidebarBorder.Background = dark
                ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xCC, 0x1C, 0x1C, 0x1E))
                : new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xCC, 0xF2, 0xF2, 0xF7));
        }

        private void RefreshGroups()
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var newGroups = WindowEnumerator.GetAppGroups(hwnd);
            var toRemove = _groups.Where(g => !newGroups.Any(n => n.AppName == g.AppName)).ToList();
            foreach (var g in toRemove) _groups.Remove(g);
            foreach (var ng in newGroups)
            {
                var existing = _groups.FirstOrDefault(g => g.AppName == ng.AppName);
                if (existing == null)
                    _groups.Add(ng);
                else
                {
                    existing.Preview = ng.Preview;
                    existing.Windows.Clear();
                    foreach (var w in ng.Windows) existing.Windows.Add(w);
                }
            }
        }

        private void ShowSidebar()
        {
            if (_visible) return;
            _visible = true;
            var transform = SidebarBorder.RenderTransform as TranslateTransform ?? new TranslateTransform();
            SidebarBorder.RenderTransform = transform;
            transform.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-152, 0, TimeSpan.FromMilliseconds(220))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        private void HideSidebar()
        {
            if (!_visible) return;
            _visible = false;
            var transform = SidebarBorder.RenderTransform as TranslateTransform ?? new TranslateTransform();
            SidebarBorder.RenderTransform = transform;
            transform.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, -152, TimeSpan.FromMilliseconds(220))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        }

        private void GroupCard_Click(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is AppGroup group)
                group.FocusGroup();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshGroups();

        private void SetupTrayIcon()
        {
            _trayIcon = new WinForms.NotifyIcon
            {
                Text = "Stage Manager",
                Visible = true,
                Icon = System.Drawing.SystemIcons.Application
            };
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Pin/Unpin", null, (s, e) => { _pinned = !_pinned; if (_pinned) ShowSidebar(); });
            menu.Items.Add("Refresh", null, (s, e) => RefreshGroups());
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => { _trayIcon.Visible = false; System.Windows.Application.Current.Shutdown(); });
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (s, e) => { _pinned = !_pinned; if (_pinned) ShowSidebar(); else HideSidebar(); };
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
            _trayIcon.Visible = false;
            base.OnClosed(e);
        }
    }

    public class CountToVisibilityConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            => (value is int count && count > 1) ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            => throw new NotImplementedException();
    }
}

