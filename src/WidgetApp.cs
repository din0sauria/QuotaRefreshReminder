using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Application = System.Windows.Application;
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;
using MenuItem = System.Windows.Controls.MenuItem;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using Cursors = System.Windows.Input.Cursors;
using DataFormats = System.Windows.DataFormats;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Path = System.Windows.Shapes.Path;
using TextBox = System.Windows.Controls.TextBox;

namespace QuotaRefreshReminder
{
    internal static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct ACCENT_POLICY
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWCOMPOSITIONATTRIBDATA
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const long WS_THICKFRAME = 0x00040000L;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint MONITOR_DEFAULTTONEAREST = 2;

        public const int WM_NCCALCSIZE = 0x0083;
        public const int WM_NCHITTEST = 0x0084;
    }

    public static class Program
    {
        private const string MutexName = "Local\\QuotaRefreshReminder.SingleInstance";
        private const string ShowEventName = "Local\\QuotaRefreshReminder.ShowWindow";
        private static EventWaitHandle _showEvent;

        [STAThread]
        public static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                try
                {
                    Directory.CreateDirectory(SettingsStore.SettingsDir);
                    File.WriteAllText(System.IO.Path.Combine(SettingsStore.SettingsDir, "crash.log"), Convert.ToString(e.ExceptionObject));
                }
                catch { }
            };
            NativeMethods.SetProcessDPIAware();
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (EventWaitHandle existing = EventWaitHandle.OpenExisting(ShowEventName))
                        {
                            existing.Set();
                        }
                    }
                    catch { }
                    return;
                }

                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                MainWindowController controller = new MainWindowController(args);
                ThreadPool.RegisterWaitForSingleObject(_showEvent, delegate
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate { controller.ShowAndActivate(); }));
                }, null, -1, false);

                controller.ShowAndActivate();
                app.Run();
                GC.KeepAlive(mutex);            }
        }
    }

    internal class DarkTrayColorTable : ProfessionalColorTable
    {
        public override System.Drawing.Color MenuBorder { get { return System.Drawing.Color.FromArgb(70, 70, 78); } }
        public override System.Drawing.Color MenuItemBorder { get { return System.Drawing.Color.FromArgb(70, 70, 78); } }
        public override System.Drawing.Color MenuItemSelected { get { return System.Drawing.Color.FromArgb(62, 62, 72); } }
        public override System.Drawing.Color MenuItemSelectedGradientBegin { get { return System.Drawing.Color.FromArgb(62, 62, 72); } }
        public override System.Drawing.Color MenuItemSelectedGradientEnd { get { return System.Drawing.Color.FromArgb(62, 62, 72); } }
        public override System.Drawing.Color MenuItemPressedGradientBegin { get { return System.Drawing.Color.FromArgb(80, 80, 92); } }
        public override System.Drawing.Color MenuItemPressedGradientEnd { get { return System.Drawing.Color.FromArgb(80, 80, 92); } }
        public override System.Drawing.Color MenuStripGradientBegin { get { return System.Drawing.Color.FromArgb(40, 40, 46); } }
        public override System.Drawing.Color MenuStripGradientEnd { get { return System.Drawing.Color.FromArgb(40, 40, 46); } }
        public override System.Drawing.Color ImageMarginGradientBegin { get { return System.Drawing.Color.FromArgb(40, 40, 46); } }
        public override System.Drawing.Color ImageMarginGradientMiddle { get { return System.Drawing.Color.FromArgb(40, 40, 46); } }
        public override System.Drawing.Color ImageMarginGradientEnd { get { return System.Drawing.Color.FromArgb(40, 40, 46); } }
    }

    public class MainWindowController
    {
        private const double FullWidth = 368;
        private const double MiniWidth = 596;

        private readonly Window _win;
        private readonly WidgetSettings _settings;
        private readonly string _exePath;
        private readonly DispatcherTimer _timer;
        private readonly ToggleSwitch _tglNotify = new ToggleSwitch();
        private readonly ToggleSwitch _tglAuto = new ToggleSwitch();
        private readonly ToggleSwitch _tglTopmost = new ToggleSwitch();
        private readonly ToggleSwitch _tglSound = new ToggleSwitch();
        private readonly ToggleSwitch _tglStartup = new ToggleSwitch();
        private readonly ToggleSwitch _tglCodexAuto = new ToggleSwitch();
        private readonly ToggleSwitch _tglFiveHour = new ToggleSwitch();
        private readonly ToggleSwitch _tglDot = new ToggleSwitch();
        private DispatcherTimer _codexAutoTimer;
        private DispatcherTimer _codexStartTimer;

        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private bool _exitRequested;
        private bool _trayHintShown;
        private bool _clickThrough;
        private IntPtr _hwnd;
        private FrostedGlassService _frosted;

        // Editor state
        private string _editingId = QuotaKinds.FiveHour;
        private bool _editorRemainMode = true;
        private bool _lastEditorRemainMode = true;
        private bool _updatingEditorUi;

        // Settings state
        private bool _updatingSettingsUi;

        // Card click vs drag tracking
        private Point _downPoint;
        private bool _hasDownPoint;

        // Context menu checkable items
        private MenuItem _miCompact;
        private MenuItem _miTopmost;
        private MenuItem _miClickThrough;
        private MenuItem _miStartup;

        public MainWindowController(string[] args)
        {
            _exePath = Assembly.GetExecutingAssembly().Location;
            _settings = SettingsStore.Load(DateTime.Now);

            string xaml = LoadXamlResource("QuotaRefreshReminder.MainWindow.xaml");
            _win = (Window)XamlReader.Parse(xaml);
            _win.Resources.MergedDictionaries.Clear(); // 保留 Window.Resources 中的样式资源

            _win.SourceInitialized += OnSourceInitialized;
            _win.Loaded += OnLoaded;
            _win.Closing += OnClosing;
            _win.LocationChanged += OnLocationChanged;

            _tglNotify.Width = 40; _tglNotify.Height = 24;
            _tglAuto.Width = 40; _tglAuto.Height = 24;
            _tglTopmost.Width = 40; _tglTopmost.Height = 24;
            _tglSound.Width = 40; _tglSound.Height = 24;
            _tglStartup.Width = 40; _tglStartup.Height = 24;
            _tglCodexAuto.Width = 40; _tglCodexAuto.Height = 24;
            _tglFiveHour.Width = 40; _tglFiveHour.Height = 24;

            Host("NotifyToggleHost").Children.Add(_tglNotify);
            Host("AutoToggleHost").Children.Add(_tglAuto);
            Host("TopmostToggleHost").Children.Add(_tglTopmost);
            Host("SoundToggleHost").Children.Add(_tglSound);
            Host("StartupToggleHost").Children.Add(_tglStartup);
            Host("CodexAutoToggleHost").Children.Add(_tglCodexAuto);
            Host("FiveHourToggleHost").Children.Add(_tglFiveHour);
            _tglDot.Width = 40; _tglDot.Height = 24;
            Host("DotToggleHost").Children.Add(_tglDot);

            ApplyTheme(_settings.DarkTheme);
            WireUiEvents();
            BuildContextMenu();
            BuildTrayIcon();
            SetCompactMode(_settings.Compact, false);

            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Interval = TimeSpan.FromMilliseconds(250);
            _timer.Tick += OnTimerTick;
            _timer.Start();

            RefreshCountdowns(true);
            UpdateFooterStatus();

            // 每分钟自动静默同步 Codex（有新会话记录时才覆盖目标时间）
            _codexAutoTimer = new DispatcherTimer(DispatcherPriority.Background);
            _codexAutoTimer.Interval = TimeSpan.FromMinutes(1);
            _codexAutoTimer.Tick += delegate
            {
                if (!_settings.CodexAutoSyncOff) SyncFromCodex(true);
            };
            _codexAutoTimer.Start();

            _codexStartTimer = new DispatcherTimer(DispatcherPriority.Background);
            _codexStartTimer.Interval = TimeSpan.FromSeconds(3);
            _codexStartTimer.Tick += delegate
            {
                _codexStartTimer.Stop();
                if (!_settings.CodexAutoSyncOff) SyncFromCodex(true);
            };
            _codexStartTimer.Start();
        }

        private string LoadXamlResource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidOperationException("Missing embedded resource: " + name);
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
        }

        private T Find<T>(string name) where T : class
        {
            T obj = _win.FindName(name) as T;
            if (obj == null) throw new InvalidOperationException("Control not found: " + name);
            return obj;
        }

        private Grid Host(string name) { return Find<Grid>(name); }
        private Border Bdr(string name) { return Find<Border>(name); }
        private TextBlock Txt(string name) { return Find<TextBlock>(name); }
        private TextBox Tb(string name) { return Find<TextBox>(name); }
        private Button Btn(string name) { return Find<Button>(name); }
        private Path PathOf(string name) { return Find<Path>(name); }

        private Brush ResBrush(string key)
        {
            return _win.Resources[key] as Brush;
        }

        #region Window setup, Acrylic, Chrome

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(_win).Handle;
            _frosted = new FrostedGlassService(_win, _hwnd, Find<System.Windows.Controls.Image>("FrostedImage"),
                delegate { return _settings.AcrylicAlpha; },
                delegate { return _settings.DarkTheme; });
            _frosted.Start();
            Border rootBorder = Find<Border>("RootBorder");
            System.Windows.Controls.Panel rootContent = rootBorder.Child as System.Windows.Controls.Panel;
            _win.SizeChanged += delegate
            {
                if (rootContent != null && rootBorder != null)
                    rootContent.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, rootBorder.ActualWidth, rootBorder.ActualHeight), 23, 23);
                if (_frosted != null) { _frosted.RefreshSizeImmediate(); _frosted.ScheduleInitial(); }
            };
            if (rootContent != null && rootBorder != null)
                rootContent.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, rootBorder.ActualWidth, rootBorder.ActualHeight), 23, 23);
            ApplyAcrylic();
        }

        private void ApplyAcrylic()
        {
            if (_frosted != null) _frosted.RefreshTint();
        }

        private void ApplyTheme(bool dark)
        {
            _settings.DarkTheme = dark;
            if (dark)
            {
                SetResColor("TextPrimaryBrush", "#FFFFFF");
                SetResColor("TextSecondaryBrush", "#DDE0E8");
                SetResColor("CardBgBrush", "#20FFFFFF");
                SetResColor("CardHoverBrush", "#2EFFFFFF");
                SetResColor("CardBorderBrush", "#2CFFFFFF");
                SetResColor("ControlBgBrush", "#24FFFFFF");
                SetResColor("ControlHoverBrush", "#3AFFFFFF");
                SetResColor("EditorCardBgBrush", "#F61B1D26");
                SetResColor("OverlayDimBrush", "#80000000");
                SetResColor("RingTrackBrush", "#30FFFFFF");
                SetResColor("BlueBgBrush", "#4D0A84FF");
                SetResColor("PurpleBgBrush", "#4DBF5AF2");
                SetResColor("OrangeBgBrush", "#4DFF9F0A");
                SetResColor("BlueTextBrush", "#63B8FF");
                SetResColor("PurpleTextBrush", "#DEA3FF");
                SetResColor("OrangeTextBrush", "#FFC04D");
                SetResColor("PopupBgBrush", "#F228282E");
                SetResColor("PopupBorderBrush", "#38FFFFFF");
                SetResColor("MenuHoverBrush", "#28FFFFFF");
                _win.Resources["BorderGlassBrush"] = new LinearGradientBrush(
                    Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), new Point(0, 0), new Point(1, 1));
            }
            else
            {
                SetResColor("TextPrimaryBrush", "#1D1D1F");
                SetResColor("TextSecondaryBrush", "#45454B");
                SetResColor("CardBgBrush", "#8AFFFFFF");
                SetResColor("CardHoverBrush", "#B8FFFFFF");
                SetResColor("CardBorderBrush", "#BFFFFFFF");
                SetResColor("ControlBgBrush", "#14000000");
                SetResColor("ControlHoverBrush", "#26000000");
                SetResColor("EditorCardBgBrush", "#FAF5F5FA");
                SetResColor("OverlayDimBrush", "#40000000");
                SetResColor("RingTrackBrush", "#24000000");
                SetResColor("BlueBgBrush", "#220A84FF");
                SetResColor("PurpleBgBrush", "#22BF5AF2");
                SetResColor("OrangeBgBrush", "#26FF9F0A");
                SetResColor("BlueTextBrush", "#005FCC");
                SetResColor("PurpleTextBrush", "#8418C9");
                SetResColor("OrangeTextBrush", "#A65F00");
                SetResColor("PopupBgBrush", "#FAF7F7FA");
                SetResColor("PopupBorderBrush", "#26000000");
                SetResColor("MenuHoverBrush", "#12000000");
                _win.Resources["BorderGlassBrush"] = new LinearGradientBrush(
                    Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), new Point(0, 0), new Point(1, 1));
            }
            PathOf("ThemeIcon").Fill = ResBrush("TextPrimaryBrush");
            Find<GradientStop>("SheenTopStop").Color = dark ? Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF);
            UpdateTopmostVisual();
            ApplyAcrylic();
        }

        private void SetResColor(string key, string hex)
        {
            _win.Resources[key] = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            bool restored = false;
            if (_settings.X >= 0 && _settings.Y >= 0)
            {
                _win.Left = _settings.X;
                _win.Top = _settings.Y;
                _win.UpdateLayout();
                ClampToNearestMonitor();
                restored = Math.Abs(_win.Left - _settings.X) < 200 && Math.Abs(_win.Top - _settings.Y) < 200;
            }
            if (!restored) MoveToBottomRight();
        }

        private Rect GetMonitorWorkAreaDips()
        {
            if (_hwnd != IntPtr.Zero)
            {
                IntPtr mon = NativeMethods.MonitorFromWindow(_hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
                if (NativeMethods.GetMonitorInfo(mon, ref mi))
                {
                    double scale = 1.0;
                    PresentationSource ps = PresentationSource.FromVisual(_win);
                    if (ps != null && ps.CompositionTarget != null) scale = ps.CompositionTarget.TransformToDevice.M11;
                    return new Rect(mi.rcWork.Left / scale, mi.rcWork.Top / scale,
                        (mi.rcWork.Right - mi.rcWork.Left) / scale, (mi.rcWork.Bottom - mi.rcWork.Top) / scale);
                }
            }
            return SystemParameters.WorkArea;
        }

        private void ClampToNearestMonitor()
        {
            _win.UpdateLayout();
            Rect work = GetMonitorWorkAreaDips();
            double w = _win.ActualWidth > 0 ? _win.ActualWidth : _win.Width;
            double h = _win.ActualHeight > 0 ? _win.ActualHeight : 480;
            double left = _win.Left, top = _win.Top;
            if (left + w > work.Right) left = work.Right - w;
            if (top + h > work.Bottom) top = work.Bottom - h;
            if (left < work.Left) left = work.Left;
            if (top < work.Top) top = work.Top;
            _win.Left = left;
            _win.Top = top;
        }

        private void MoveToBottomRight()
        {
            Rect work = GetMonitorWorkAreaDips();
            _win.UpdateLayout();
            double w = _win.ActualWidth > 0 ? _win.ActualWidth : _win.Width;
            double h = _win.ActualHeight > 0 ? _win.ActualHeight : 480;
            _win.Left = work.Right - w - 24;
            _win.Top = work.Bottom - h - 24;
            SaveSettings();
            if (_frosted != null) _frosted.ScheduleInitial();
        }

        private void SavePosition()
        {
            if (_win.Left == double.NaN || _win.Top == double.NaN) return;
            _settings.X = _win.Left;
            _settings.Y = _win.Top;
            SaveSettings();
        }

        private void SaveSettings()
        {
            try { SettingsStore.Save(_settings); }
            catch { }
        }

        #endregion

        #region UI wiring

        private void WireUiEvents()
        {
            Grid header = Host("HeaderBar");
            header.Background = Brushes.Transparent;
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { _win.DragMove(); } catch { }
                    SavePosition();
                }
            };

            Grid mini = Host("MiniPanel");
            mini.Background = Brushes.Transparent;
            mini.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
                if (IsInsideNamed(e.OriginalSource as DependencyObject, "MiniCellFive") ||
                    IsInsideNamed(e.OriginalSource as DependencyObject, "MiniCellWeek") ||
                    IsInsideNamed(e.OriginalSource as DependencyObject, "MiniCellDot")) return;
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { _win.DragMove(); } catch { }
                    SavePosition();
                }
            };

            // 卡片点击 / 编辑按钮
            WireCard("CardFive", "EditFive", "BadgeFive", QuotaKinds.FiveHour);
            WireCard("CardWeek", "EditWeek", "BadgeWeek", QuotaKinds.Weekly);
            WireCard("CardDot", "EditDot", "BadgeDot", QuotaKinds.Dot);

            Btn("EditFive").Click += delegate { OpenEditor(QuotaKinds.FiveHour); };
            Btn("EditWeek").Click += delegate { OpenEditor(QuotaKinds.Weekly); };
            Btn("EditDot").Click += delegate { OpenEditor(QuotaKinds.Dot); };

            Btn("BadgeFive").Click += delegate { RestartCycle(QuotaKinds.FiveHour); };
            Btn("BadgeWeek").Click += delegate { RestartCycle(QuotaKinds.Weekly); };
            Btn("BadgeDot").Click += delegate { RestartCycle(QuotaKinds.Dot); };

            WireMiniCell("MiniCellFive", QuotaKinds.FiveHour);
            WireMiniCell("MiniCellWeek", QuotaKinds.Weekly);
            WireMiniCell("MiniCellDot", QuotaKinds.Dot);

            Btn("MiniToggleBtn").Click += delegate { SetCompactMode(true, true); };
            Btn("MiniExpandBtn").Click += delegate { SetCompactMode(false, true); };
            Btn("HideBtn").Click += delegate { HideToTray(); };
            Btn("MiniHideBtn").Click += delegate { HideToTray(); };
            Btn("ThemeBtn").Click += delegate
            {
                ApplyTheme(!_settings.DarkTheme);
                SaveSettings();
            };
            Btn("HeaderPinBtn").Click += delegate { ToggleTopmost(); };
            Btn("SettingsBtn").Click += delegate { OpenSettings(); };

            // Codex 一键同步入口
            Btn("CodexSyncBtn").Click += delegate { SyncFromCodex(); };
            Btn("CodexSyncBtn").MouseRightButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e) { ShowCodexSyncMenu(); e.Handled = true; };
            Btn("CodexImportBtn").Click += delegate { SyncFromCodex(); };
            Btn("CodexBrowseBtn").Click += delegate { ChooseCodexDir(true); };
            Btn("CodexDefaultBtn").Click += delegate
            {
                _settings.CodexDir = "";
                _settings.CodexLastEventTicks = 0;
                SaveSettings();
                SyncSettingsUi();
                UpdateFooterStatus();
                SyncFromCodex();
            };

            // 编辑器
            Btn("EditorCloseBtn").Click += delegate { CloseEditor(); };
            Btn("EditorSaveBtn").Click += delegate { SaveEditor(); };
            Btn("SegRemainBtn").Click += delegate { SwitchEditorTab(true, true); };
            Btn("SegClockBtn").Click += delegate { SwitchEditorTab(false, true); };
            Btn("RestartCycleBtn").Click += delegate
            {
                RestartCycle(_editingId);
                CloseEditor();
            };

            Tb("DaysBox").TextChanged += EditorInputChanged;
            Tb("HoursBox").TextChanged += EditorInputChanged;
            Tb("MinsBox").TextChanged += EditorInputChanged;
            Tb("ResetTimeBox").TextChanged += EditorInputChanged;
            Find<DatePicker>("ResetDatePicker").SelectedDateChanged += delegate
            {
                if (!_updatingEditorUi) UpdateEditorPreview();
            };

            Tb("ResetTimeBox").LostFocus += delegate { NormalizeSmartClockText(); };
            Tb("ResetTimeBox").KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    NormalizeSmartClockText();
                }
            };

            Tb("DaysBox").KeyDown += NumKeyDown;
            Tb("HoursBox").KeyDown += NumKeyDown;
            Tb("MinsBox").KeyDown += NumKeyDown;

            Tb("DaysBox").PreviewTextInput += DigitOnly;
            Tb("HoursBox").PreviewTextInput += DigitOnly;
            Tb("MinsBox").PreviewTextInput += DigitOnly;

            WireStepper("DaysBox", "DaysBoxHost", "DaysUp", "DaysDown", 1, 365);
            WireStepper("HoursBox", "HoursBoxHost", "HoursUp", "HoursDown", 1, 23);
            WireStepper("MinsBox", "MinsBoxHost", "MinsUp", "MinsDown", 1, 59);

            // 设置面板
            Btn("SettingsCloseBtn").Click += delegate { CloseSettings(true); };
            Btn("SettingsDoneBtn").Click += delegate { CloseSettings(true); };
            Btn("DarkThemeSegBtn").Click += delegate { ApplyTheme(true); SaveSettings(); SyncSettingsUi(); };
            Btn("LightThemeSegBtn").Click += delegate { ApplyTheme(false); SaveSettings(); SyncSettingsUi(); };

            Slider slider = Find<Slider>("AlphaSlider");
            slider.ValueChanged += delegate
            {
                if (_updatingSettingsUi) return;
                _settings.AcrylicAlpha = (int)Math.Round(slider.Value);
                Txt("AlphaValueText").Text = Math.Round(slider.Value / 255.0 * 100) + "%";
                ApplyAcrylic();
            };
            slider.PreviewMouseLeftButtonUp += delegate { SaveSettings(); };

            _tglTopmost.Toggled += delegate
            {
                _settings.Topmost = _tglTopmost.IsOn;
                _win.Topmost = _settings.Topmost;
                UpdateTopmostVisual();
                SaveSettings();
            };
            _tglSound.Toggled += delegate
            {
                _settings.SoundEnabled = _tglSound.IsOn;
                SaveSettings();
            };
            _tglStartup.Toggled += delegate
            {
                try
                {
                    StartupHelper.SetEnabled(_tglStartup.IsOn, _exePath);
                    _trayMenu.Items["miStartup"].Text = "开机自动启动";
                    ((ToolStripMenuItem)_trayMenu.Items["miStartup"]).Checked = _tglStartup.IsOn;
                }
                catch
                {
                    _tglStartup.IsOn = !_tglStartup.IsOn;
                }
            };

            _tglCodexAuto.Toggled += delegate
            {
                _settings.CodexAutoSyncOff = !_tglCodexAuto.IsOn;
                SaveSettings();
            };
            _tglFiveHour.Toggled += delegate
            {
                if (_updatingSettingsUi) return;
                _settings.FiveHourHidden = !_tglFiveHour.IsOn;
                SaveSettings();
                ApplyFiveHourVisibility();
            };
            _tglDot.Toggled += delegate
            {
                if (_updatingSettingsUi) return;
                _settings.DotHidden = !_tglDot.IsOn;
                SaveSettings();
                ApplyFiveHourVisibility();
                RefreshCountdowns(true);
            };
            _tglNotify.Toggled += delegate { };

            Btn("CenterWindowBtn").Click += delegate
            {
                MoveToBottomRight();
                CloseSettings(true);
            };

            _win.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (Bdr("EditorOverlay").Visibility == Visibility.Visible) { CloseEditor(); e.Handled = true; }
                    else if (Bdr("SettingsOverlay").Visibility == Visibility.Visible) { CloseSettings(true); e.Handled = true; }
                }
            };
        }

        private bool IsInsideButton(DependencyObject d)
        {
            while (d != null)
            {
                if (d is Button || d is DatePicker) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        private bool IsInsideNamed(DependencyObject d, string name)
        {
            while (d != null)
            {
                if (d is FrameworkElement && ((FrameworkElement)d).Name == name) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        private void WireCard(string cardName, string editBtnName, string badgeBtnName, string id)
        {
            Border card = Bdr(cardName);
            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _downPoint = e.GetPosition(_win);
                _hasDownPoint = true;
            };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_hasDownPoint) return;
                _hasDownPoint = false;
                Point p = e.GetPosition(_win);
                if (Math.Abs(p.X - _downPoint.X) < 6 && Math.Abs(p.Y - _downPoint.Y) < 6)
                {
                    DependencyObject src = e.OriginalSource as DependencyObject;
                    string badgeName = Find<Button>(badgeBtnName).Name;
                    string ebName = Find<Button>(editBtnName).Name;
                    if (!IsInsideNamed(src, badgeName) && !IsInsideNamed(src, ebName))
                    {
                        OpenEditor(id);
                    }
                }
            };
        }

        private void WireMiniCell(string cellName, string id)
        {
            StackPanel sp = Find<StackPanel>(cellName);
            sp.Background = Brushes.Transparent;
            bool dragging = false, justDragged = false;
            Point downPos = new Point();
            sp.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                downPos = e.GetPosition(_win);
                dragging = false;
                justDragged = false;
                sp.CaptureMouse();
                e.Handled = true;
            };
            sp.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!dragging && e.LeftButton == MouseButtonState.Pressed && sp.IsMouseCaptured)
                {
                    Point cur = e.GetPosition(_win);
                    if (Math.Abs(cur.X - downPos.X) > 4 || Math.Abs(cur.Y - downPos.Y) > 4)
                    {
                        dragging = true;
                        justDragged = true;
                        sp.ReleaseMouseCapture();
                        try { _win.DragMove(); } catch { }
                        SavePosition();
                    }
                }
            };
            sp.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (sp.IsMouseCaptured) sp.ReleaseMouseCapture();
                bool openEditor = !dragging && !justDragged;
                dragging = false;
                justDragged = false;
                if (openEditor) { e.Handled = true; OpenEditor(id); }
            };
        }

        private void DigitOnly(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !System.Text.RegularExpressions.Regex.IsMatch(e.Text, @"^\d+$");
        }

        private void NumKeyDown(object sender, KeyEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null) return;
            int delta = e.Key == Key.Up ? 1 : (e.Key == Key.Down ? -1 : 0);
            if (delta != 0)
            {
                e.Handled = true;
                int max = box.Name == "DaysBox" ? 365 : (box.Name == "HoursBox" ? 23 : 59);
                StepValue(box, delta, max);
            }
        }

        private void WireStepper(string boxName, string hostName, string upName, string downName, int step, int max)
        {
            Btn(upName).Click += delegate { StepValue(Tb(boxName), step, max); };
            Btn(downName).Click += delegate { StepValue(Tb(boxName), -step, max); };
            Bdr(hostName).PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                StepValue(Tb(boxName), e.Delta > 0 ? step : -step, max);
            };
        }

        private void StepValue(TextBox box, int delta, int max)
        {
            int val;
            if (!int.TryParse(box.Text, out val)) val = 0;
            val += delta;
            if (val < 0) val = max; // 循环步进手感更好
            if (val > max) val = 0;
            box.Text = val.ToString(CultureInfo.InvariantCulture);
            box.CaretIndex = box.Text.Length;
        }

        #endregion

        #region Editor overlay

        public void OpenEditor(string id)
        {
            ShowAndActivate();
            CloseSettings(false);

            if (_settings.Compact) SetCompactMode(false, true);
            _editingId = id;
            QuotaItem item = _settings.GetItem(id);
            Txt("EditorTitle").Text = "设置 " + QuotaKinds.TitleOf(id);

            _tglNotify.IsOn = item.NotifyEnabled;
            _tglAuto.IsOn = item.AutoAdvance;

            if (id == QuotaKinds.FiveHour)
                Txt("RuleCaption").Text = "定时每 5 小时刷新：从填入的刷新时刻起，每满 5 小时自动顺延一次";
            else if (id == QuotaKinds.Weekly)
                Txt("RuleCaption").Text = "每周固定星期与时间刷新：到期后自动顺延 7 天，刷新时刻不变";
            else
                Txt("RuleCaption").Text = "每日固定时间刷新：到期后自动顺延至次日同一时刻";

            BuildPresets(id);
            BuildQuickDayChips(id);

            _updatingEditorUi = true;
            DateTime now = DateTime.Now;
            DateTime target = item.GetTargetLocal();
            if (target <= now) target = now.AddSeconds(QuotaKinds.PeriodSeconds(id));
            SetRemainingBoxesFromSpan(target - now);

            _updatingEditorUi = false;

            // dot 每日固定时间更常用“按刷新时间”，其余默认上次选择
            bool preferRemain = id == QuotaKinds.Dot ? false : _lastEditorRemainMode;
            SwitchEditorTab(preferRemain, true);
            Btn("EditorSaveBtn").ToolTip = "保存后立即按新的刷新时间倒计时";

            Bdr("EditorOverlay").Visibility = Visibility.Visible;
            _win.Dispatcher.BeginInvoke(new Action(delegate
            {
                TextBox focusBox = _editorRemainMode ? Tb("HoursBox") : Tb("ResetTimeBox");
                focusBox.Focus();
                focusBox.SelectAll();
            }), DispatcherPriority.Input);
        }

        public void CloseEditor()
        {
            Bdr("EditorOverlay").Visibility = Visibility.Collapsed;
        }

        private void BuildPresets(string id)
        {
            WrapPanel panel = Find<WrapPanel>("PresetPanel");
            panel.Children.Clear();
            List<KeyValuePair<string, int>> presets = new List<KeyValuePair<string, int>>();
            if (id == QuotaKinds.FiveHour)
            {
                presets.Add(new KeyValuePair<string, int>("5小时", 300));
                presets.Add(new KeyValuePair<string, int>("4小时", 240));
                presets.Add(new KeyValuePair<string, int>("3小时", 180));
                presets.Add(new KeyValuePair<string, int>("2小时", 120));
                presets.Add(new KeyValuePair<string, int>("30分", 30));
            }
            else if (id == QuotaKinds.Weekly)
            {
                presets.Add(new KeyValuePair<string, int>("7天", 10080));
                presets.Add(new KeyValuePair<string, int>("5天", 7200));
                presets.Add(new KeyValuePair<string, int>("3天", 4320));
                presets.Add(new KeyValuePair<string, int>("1天", 1440));
            }
            else
            {
                presets.Add(new KeyValuePair<string, int>("24小时", 1440));
                presets.Add(new KeyValuePair<string, int>("12小时", 720));
                presets.Add(new KeyValuePair<string, int>("6小时", 360));
                presets.Add(new KeyValuePair<string, int>("1小时", 60));
            }

            foreach (KeyValuePair<string, int> kv in presets)
            {
                int minutes = kv.Value;
                Button b = MakeChipButton(kv.Key, 11);
                b.Margin = new Thickness(0, 0, 7, 0);
                b.Click += delegate
                {
                    _updatingEditorUi = true;
                    Tb("DaysBox").Text = (minutes / 1440).ToString(CultureInfo.InvariantCulture);
                    Tb("HoursBox").Text = ((minutes % 1440) / 60).ToString(CultureInfo.InvariantCulture);
                    Tb("MinsBox").Text = (minutes % 60).ToString(CultureInfo.InvariantCulture);
                    _updatingEditorUi = false;
                    UpdateEditorPreview();
                };
                panel.Children.Add(b);
            }
        }

        private void BuildQuickDayChips(string id)
        {
            WrapPanel panel = Find<WrapPanel>("QuickDayPanel");
            panel.Children.Clear();

            if (id == QuotaKinds.Weekly)
            {
                string[] labels = new string[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
                for (int i = 0; i < 7; i++)
                {
                    DayOfWeek dow = (DayOfWeek)((i + 1) % 7);
                    Button b = MakeChipButton(labels[i], 11);
                    b.Padding = new Thickness(8, 4, 8, 4);
                    b.Margin = new Thickness(0, 0, 4, 0);
                    b.Click += delegate
                    {
                        DateTime next = TimeInputParser.NextWeeklyOccurrence(DateTime.Now, dow, ReadTimeBoxTimeOfDay());
                        ApplyClockFields(next);
                    };
                    panel.Children.Add(b);
                }
            }
            else
            {
                AddDayChip(panel, "今天", delegate { DateTime t = DateTime.Today; ApplyDateOnly(t); });
                AddDayChip(panel, "明天", delegate { ApplyDateOnly(DateTime.Today.AddDays(1)); });
                AddDayChip(panel, "后天", delegate { ApplyDateOnly(DateTime.Today.AddDays(2)); });
                if (id == QuotaKinds.FiveHour)
                {
                    AddDayChip(panel, "下个5小时档", delegate { ApplyClockFields(TimeInputParser.NextFiveHourSlot(DateTime.Now)); });
                }
                else
                {
                    AddDayChip(panel, "次日 0点", delegate { ApplyClockFields(DateTime.Today.AddDays(1)); });
                }
            }
        }

        private void AddDayChip(WrapPanel panel, string label, Action action)
        {
            Button b = MakeChipButton(label, 11);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.Click += delegate { action(); };
            panel.Children.Add(b);
        }

        private Button MakeChipButton(string content, double fontSize)
        {
            Button b = new Button();
            b.Content = content;
            b.Style = (Style)_win.Resources["PillButtonStyle"];
            b.Padding = new Thickness(11, 4, 11, 4);
            b.FontSize = fontSize;
            b.Foreground = ResBrush("TextPrimaryBrush");
            return b;
        }

        private void ApplyDateOnly(DateTime date)
        {
            _updatingEditorUi = true;
            Find<DatePicker>("ResetDatePicker").SelectedDate = date.Date;
            _updatingEditorUi = false;
            UpdateEditorPreview();
        }

        private TimeSpan ReadTimeBoxTimeOfDay()
        {
            string[] parts = Tb("ResetTimeBox").Text.Trim().Split(':');
            int h, m;
            if (parts.Length >= 2 && int.TryParse(parts[0], out h) && int.TryParse(parts[1], out m))
                return new TimeSpan(Math.Max(0, Math.Min(23, h)), Math.Max(0, Math.Min(59, m)), 0);
            return DateTime.Now.TimeOfDay;
        }

        private void ApplyClockFields(DateTime target)
        {
            _updatingEditorUi = true;
            Find<DatePicker>("ResetDatePicker").SelectedDate = target.Date;
            Tb("ResetTimeBox").Text = target.ToString("HH:mm", CultureInfo.InvariantCulture);
            _updatingEditorUi = false;
            UpdateEditorPreview();
        }

        private void SwitchEditorTab(bool remain, bool syncFromOther)
        {
            if (syncFromOther)
            {
                DateTime target; string err;
                bool ok = TryGetEditorTarget(out target, out err);
                if (!ok)
                {
                    DateTime t = _settings.GetItem(_editingId).GetTargetLocal();
                    target = t > DateTime.Now ? t : DateTime.Now.AddSeconds(QuotaKinds.PeriodSeconds(_editingId));
                }

                _updatingEditorUi = true;
                if (remain)
                {
                    SetRemainingBoxesFromSpan(target - DateTime.Now);
                }
                else
                {
                    Find<DatePicker>("ResetDatePicker").SelectedDate = target.Date;
                    Tb("ResetTimeBox").Text = target.ToString("HH:mm", CultureInfo.InvariantCulture);
                }
                _updatingEditorUi = false;
            }

            _editorRemainMode = remain;
            if (!remain) _lastEditorRemainMode = false;
            else _lastEditorRemainMode = true;

            Find<StackPanel>("RemainPanel").Visibility = remain ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("ClockPanel").Visibility = remain ? Visibility.Collapsed : Visibility.Visible;
            StyleSegButton(Btn("SegRemainBtn"), remain);
            StyleSegButton(Btn("SegClockBtn"), !remain);
            UpdateEditorPreview();
        }

        private void StyleSegButton(Button b, bool active)
        {
            if (active)
            {
                b.Background = new SolidColorBrush(_settings.DarkTheme ? Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
                b.Foreground = ResBrush("TextPrimaryBrush");
                b.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                b.Background = Brushes.Transparent;
                b.Foreground = ResBrush("TextSecondaryBrush");
                b.FontWeight = FontWeights.Normal;
            }
        }

        private void SetRemainingBoxesFromSpan(TimeSpan span)
        {
            long totalMins = (long)Math.Ceiling(span.TotalMinutes);
            if (totalMins < 1) totalMins = 1;
            long days = totalMins / 1440;
            long hours = (totalMins % 1440) / 60;
            long mins = totalMins % 60;
            Tb("DaysBox").Text = days.ToString(CultureInfo.InvariantCulture);
            Tb("HoursBox").Text = hours.ToString(CultureInfo.InvariantCulture);
            Tb("MinsBox").Text = mins.ToString(CultureInfo.InvariantCulture);
        }

        private void EditorInputChanged(object sender, TextChangedEventArgs e)
        {
            if (!_updatingEditorUi && Bdr("EditorOverlay") != null && Bdr("EditorOverlay").Visibility == Visibility.Visible)
                UpdateEditorPreview();
        }

        private void NormalizeSmartClockText()
        {
            if (_updatingEditorUi || _editorRemainMode) return;
            string raw = Tb("ResetTimeBox").Text.Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\d{1,2}:\d{1,2}$")) return;

            DateTime result; string err;
            if (TimeInputParser.TryParseClock(raw, DateTime.Now, out result, out err))
            {
                ApplyClockFields(result);
            }
            else
            {
                UpdateEditorPreview();
            }
        }

        private bool TryGetEditorTarget(out DateTime target, out string error)
        {
            DateTime now = DateTime.Now;
            if (_editorRemainMode)
            {
                target = DateTime.MinValue;
                int d, h, m;
                bool okD = ParseNonNegativeInt(Tb("DaysBox").Text, out d);
                bool okH = ParseNonNegativeInt(Tb("HoursBox").Text, out h);
                bool okM = ParseNonNegativeInt(Tb("MinsBox").Text, out m);
                if (!okD || !okH || !okM)
                {
                    error = "天、小时、分钟请填写非负整数";
                    return false;
                }

                long totalSec = ((long)d * 24L + h) * 3600L + (long)m * 60L;
                if (totalSec <= 0)
                {
                    error = "剩余时间需要大于 0";
                    return false;
                }
                if (totalSec > 366L * 86400L)
                {
                    error = "剩余时间最长支持 366 天以内";
                    return false;
                }
                DateTime t = now.AddSeconds(totalSec);
                target = new DateTime(t.Ticks - (t.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Local);
                error = null;
                return true;
            }

            string clockText = Tb("ResetTimeBox").Text.Trim();
            bool isSimpleTime = System.Text.RegularExpressions.Regex.IsMatch(clockText, @"^\d{1,2}:\d{1,2}$");
            if (!isSimpleTime)
            {
                return TimeInputParser.TryParseClock(clockText, now, out target, out error);
            }

            DateTime? sel = Find<DatePicker>("ResetDatePicker").SelectedDate;
            if (!sel.HasValue)
            {
                target = DateTime.MinValue;
                error = "请选择刷新日期";
                return false;
            }
            DateTime dummy; string tmpErr;
            if (!TimeInputParser.TryParseClock(clockText, now, out dummy, out tmpErr))
            {
                target = DateTime.MinValue;
                error = "时间格式请使用 HH:mm（例如 20:30）";
                return false;
            }
            target = sel.Value.Date.Add(dummy.TimeOfDay);
            if (target <= now.AddSeconds(2))
            {
                error = "该日期与时刻已过，请选择今天稍晚时间或点击“明天”";
                return false;
            }
            error = null;
            return true;
        }

        private static bool ParseNonNegativeInt(string raw, out int value)
        {
            value = 0;
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return true;
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0;
        }

        private void UpdateEditorPreview()
        {
            if (_updatingEditorUi) return;
            DateTime target; string err;
            bool ok = TryGetEditorTarget(out target, out err);
            if (ok)
            {
                DateTime now = DateTime.Now;
                string rule = "";
                if (_tglAuto.IsOn)
                {
                    if (_editingId == QuotaKinds.FiveHour) rule = " · 之后每5小时顺延";
                    else if (_editingId == QuotaKinds.Dot) rule = " · 之后每天此时顺延";
                    else rule = " · 之后每周顺延";
                }
                Txt("PreviewText").Text = "预计刷新：" + TimeInputParser.FormatSmartDateTime(target, now) + rule;
                Txt("PreviewText").Foreground = ResBrush("TextSecondaryBrush");
            }
            else
            {
                Txt("PreviewText").Text = "提示：" + err;
                Txt("PreviewText").Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF453A"));
            }
        }

        private void SaveEditor()
        {
            NormalizeSmartClockText();
            DateTime target; string err;
            if (!TryGetEditorTarget(out target, out err))
            {
                UpdateEditorPreview();
                return;
            }
            QuotaItem item = _settings.GetItem(_editingId);
            item.SetTargetLocal(target);
            item.QuotaRemainingPercent = null;
            item.QuotaPercentEventTicks = 0;
            item.AutoAdvance = _tglAuto.IsOn;
            item.NotifyEnabled = _tglNotify.IsOn;
            item.LastNotifiedTargetTicks = 0;
            SaveSettings();
            CloseEditor();
            RefreshCountdowns(true);
        }

        private void RestartCycle(string id)
        {
            QuotaItem item = _settings.GetItem(id);
            DateTime newTarget = CountdownEngine.RestartFromNow(item, DateTime.Now);
            item.LastNotifiedTargetTicks = 0;
            SaveSettings();
            RefreshCountdowns(true);
            UpdateFooterStatus();
        }

        #endregion

        #region Settings overlay

        public void OpenSettings()
        {
            CloseEditor();
            SyncSettingsUi();
            Bdr("SettingsOverlay").Visibility = Visibility.Visible;
        }

        public void CloseSettings(bool save)
        {
            if (save) SaveSettings();
            Bdr("SettingsOverlay").Visibility = Visibility.Collapsed;
        }

        private bool _syncingCodex;

        private void SyncFromCodex(bool silentAuto = false)
        {
            if (_syncingCodex) return;
            _syncingCodex = true;
            UpdateFooterStatus();
            string customDir = _settings.CodexDir;

            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object unused)
            {
                CodexQuotaResult res = CodexReader.ReadLatest(customDir);
                _win.Dispatcher.BeginInvoke(new Action(delegate { ApplyCodexResult(res, silentAuto); }));
            });
        }

        private void ApplyCodexResult(CodexQuotaResult res, bool silentAuto)
        {
            _syncingCodex = false;

            if (silentAuto)
            {
                // 自动同步：读不到数据时完全静默，绝不弹窗打扰
                if (!res.Success) return;
                // 实时接口数据每分钟直接应用（服务端实时状态）；仅历史快照才做时间戳去重
                if (!res.IsLive)
                {
                    long eventTicks = res.EventTimeLocal > DateTime.MinValue ? res.EventTimeLocal.ToUniversalTime().Ticks : 0;
                    if (_settings.CodexLastEventTicks > 0 && eventTicks <= _settings.CodexLastEventTicks) return;
                }
            }

            if (res.Success)
            {
                DateTime nowLocal = DateTime.Now;
                // 历史快照里已过期的 resets_at 绝不写入 5h（否则 AutoAdvance 会顺推出不存在的刷新时刻）
                bool fiveFresh = res.PrimaryResetLocal.HasValue && (res.IsLive || res.PrimaryResetLocal.Value > nowLocal.AddMinutes(1));
                bool got5h = fiveFresh;
                bool gotWeek = res.SecondaryResetLocal.HasValue;
                long dataTicks = res.EventTimeLocal > DateTime.MinValue ? res.EventTimeLocal.ToUniversalTime().Ticks : DateTime.UtcNow.Ticks;
                if (got5h)
                {
                    QuotaItem five = _settings.GetItem(QuotaKinds.FiveHour);
                    five.TargetUtcTicks = res.PrimaryResetLocal.Value.ToUniversalTime().Ticks;
                    five.AutoAdvance = true;
                    if (res.PrimaryUsedPercent.HasValue)
                    {
                        five.QuotaRemainingPercent = Math.Max(0, Math.Min(100, 100 - res.PrimaryUsedPercent.Value));
                        five.QuotaPercentEventTicks = dataTicks;
                    }
                }
                if (gotWeek)
                {
                    QuotaItem week = _settings.GetItem(QuotaKinds.Weekly);
                    week.TargetUtcTicks = res.SecondaryResetLocal.Value.ToUniversalTime().Ticks;
                    week.AutoAdvance = true;
                    if (res.SecondaryUsedPercent.HasValue)
                    {
                        week.QuotaRemainingPercent = Math.Max(0, Math.Min(100, 100 - res.SecondaryUsedPercent.Value));
                        week.QuotaPercentEventTicks = dataTicks;
                    }
                }

                long evt = res.EventTimeLocal > DateTime.MinValue ? res.EventTimeLocal.ToUniversalTime().Ticks : 0;
                if (evt > _settings.CodexLastEventTicks) _settings.CodexLastEventTicks = evt;

                SaveSettings();
                RefreshCountdowns(true);
                SyncSettingsUi();
                UpdateFooterStatus();

                if (!silentAuto)
                {
                    ShowBalloon("已同步", DateTime.Now.ToString("HH:mm:ss"), System.Windows.Forms.ToolTipIcon.Info);
                }
            }
            else if (!silentAuto)
            {
                UpdateFooterStatus();
                SyncSettingsUi();
                ShowBalloon("未读取到 Codex 刷新时间", res.Error + "\n可在右键或设置中手动选择 Codex 目录。", System.Windows.Forms.ToolTipIcon.Warning);
                if (SettingsOverlayIsHidden()) OpenSettings();
            }
        }

        private void UpdateFooterStatus()
        {
            DateTime last = _settings.CodexLastEventTicks > 0
                ? new DateTime(_settings.CodexLastEventTicks, DateTimeKind.Utc).ToLocalTime()
                : DateTime.Now;
            Txt("FooterStatus").Text = "自动刷新 " + last.ToString("HH:mm");
        }

        private bool SettingsOverlayIsHidden()
        {
            UIElement el = Find<Border>("SettingsOverlay");
            return el != null && el.Visibility != Visibility.Visible;
        }

        private void ChooseCodexDir(bool syncAfterChoose)
        {
            System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog();
            dlg.Description = "请选择 Codex 目录（默认是用户目录下的 .codex 文件夹；若选其父目录会自动识别 .codex）";
            dlg.ShowNewFolderButton = false;
            try { dlg.SelectedPath = CodexReader.ResolveCodexDir(_settings.CodexDir); } catch { }
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string normalized = CodexReader.NormalizeCodexDir(dlg.SelectedPath);
                if (!string.Equals(normalized, _settings.CodexDir, StringComparison.OrdinalIgnoreCase))
                    _settings.CodexLastEventTicks = 0;
                _settings.CodexDir = normalized;
                SaveSettings();
                SyncSettingsUi();
                if (syncAfterChoose) SyncFromCodex();
            }
        }

        private void ShowCodexSyncMenu()
        {
            ContextMenu cm = new ContextMenu();
            MenuItem m1 = new MenuItem { Header = "立即从 Codex 同步（当前目录）" };
            m1.Click += delegate { SyncFromCodex(); };
            MenuItem m2 = new MenuItem { Header = "选择 Codex 目录…" };
            m2.Click += delegate { ChooseCodexDir(true); };
            MenuItem m3 = new MenuItem { Header = "使用默认目录（CODEX_HOME / ~/.codex）" };
            m3.Click += delegate
            {
                _settings.CodexDir = "";
                _settings.CodexLastEventTicks = 0;
                SaveSettings();
                SyncSettingsUi();
                SyncFromCodex();
            };
            cm.Items.Add(m1);
            cm.Items.Add(m2);
            cm.Items.Add(m3);
            cm.PlacementTarget = Btn("CodexSyncBtn");
            cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            cm.IsOpen = true;
        }

        private void SyncSettingsUi()
        {
            _updatingSettingsUi = true;
            _tglTopmost.IsOn = _settings.Topmost;
            _tglSound.IsOn = _settings.SoundEnabled;
            _tglStartup.IsOn = StartupHelper.IsEnabled();
            _tglCodexAuto.IsOn = !_settings.CodexAutoSyncOff;
            _tglFiveHour.IsOn = !_settings.FiveHourHidden;
            _tglDot.IsOn = !_settings.DotHidden;
            Slider slider = Find<Slider>("AlphaSlider");
            slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, _settings.AcrylicAlpha));
            Txt("AlphaValueText").Text = Math.Round(slider.Value / 255.0 * 100) + "%";
            StyleSegButton(Btn("DarkThemeSegBtn"), _settings.DarkTheme);
            StyleSegButton(Btn("LightThemeSegBtn"), !_settings.DarkTheme);
            string resolvedCodex = CodexReader.ResolveCodexDir(_settings.CodexDir);
            Txt("CodexDirText").Text = (string.IsNullOrWhiteSpace(_settings.CodexDir) ? "自动识别：" : "自定义：") + resolvedCodex;
            Txt("CodexDirText").ToolTip = resolvedCodex;
            _updatingSettingsUi = false;
            ApplyFiveHourVisibility();
        }

        private void ApplyFiveHourVisibility()
        {
            bool showFive = !_settings.FiveHourHidden;
            bool showDot = !_settings.DotHidden;
            Find<Border>("CardFive").Visibility = showFive ? Visibility.Visible : Visibility.Collapsed;
            Find<Border>("CardDot").Visibility = showDot ? Visibility.Visible : Visibility.Collapsed;

            StackPanel fiveCell = Find<StackPanel>("MiniCellFive");
            StackPanel weekCell = Find<StackPanel>("MiniCellWeek");
            StackPanel dotCell = Find<StackPanel>("MiniCellDot");
            fiveCell.Visibility = showFive ? Visibility.Visible : Visibility.Collapsed;
            dotCell.Visibility = showDot ? Visibility.Visible : Visibility.Collapsed;
            weekCell.Visibility = Visibility.Visible;

            Grid miniGrid = Find<Grid>("MiniItemsGrid");
            int col = 0;
            if (showFive) Grid.SetColumn(fiveCell, col++);
            Grid.SetColumn(weekCell, col++);
            if (showDot) Grid.SetColumn(dotCell, col++);
            for (int c = 0; c < miniGrid.ColumnDefinitions.Count; c++)
                miniGrid.ColumnDefinitions[c].Width = c < col ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

            if (_settings.Compact)
                _win.Width = MiniWidthForCount(col);
        }

        private static double MiniWidthForCount(int count)
        {
            return Math.Max(1, count) * 86 + 64;
        }

        private void ToggleTopmost()
        {
            _settings.Topmost = !_settings.Topmost;
            _win.Topmost = _settings.Topmost;
            UpdateTopmostVisual();
            SaveSettings();
        }

        private void UpdateTopmostVisual()
        {
            _win.Topmost = _settings.Topmost;
            PathOf("HeaderPinIcon").Stroke = new SolidColorBrush(_settings.Topmost
                ? (Color)System.Windows.Media.ColorConverter.ConvertFromString("#0A84FF")
                : (_settings.DarkTheme ? Color.FromRgb(0xA9, 0xA9, 0xB3) : Color.FromRgb(0x6E, 0x6E, 0x73)));
        }

        public void SetCompactMode(bool compact, bool persist)
        {
            _settings.Compact = compact;
            Find<StackPanel>("FullPanel").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            Host("MiniPanel").Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            int visCount = (_settings.FiveHourHidden ? 0 : 1) + 1 + (_settings.DotHidden ? 0 : 1);
            _win.Width = compact ? MiniWidthForCount(visCount) : FullWidth;
            ApplyFiveHourVisibility();
            _win.UpdateLayout();
            ClampToNearestMonitor();
            UpdateTopmostVisual();
            if (_frosted != null) { _frosted.RefreshSizeImmediate(); _frosted.ScheduleInitial(); }
            if (persist) SaveSettings();
        }

        #endregion

        #region Context menus and Tray

        private void BuildContextMenu()
        {
            ContextMenu cm = new ContextMenu();
            cm.Opened += delegate { SyncContextChecks(); };

            MenuItem m1 = new MenuItem { Header = "修改 5小时额度" };
            m1.Click += delegate { OpenEditor(QuotaKinds.FiveHour); };
            MenuItem m2 = new MenuItem { Header = "修改 周额度" };
            m2.Click += delegate { OpenEditor(QuotaKinds.Weekly); };
            MenuItem m3 = new MenuItem { Header = "修改 dot 额度" };
            m3.Click += delegate { OpenEditor(QuotaKinds.Dot); };

            cm.Items.Add(m1);
            cm.Items.Add(m2);
            cm.Items.Add(m3);
            cm.Items.Add(new Separator());

            MenuItem restart5 = new MenuItem { Header = "5小时额度：从当前时刻重新计 5 小时" };
            restart5.Click += delegate { RestartCycle(QuotaKinds.FiveHour); };
            cm.Items.Add(restart5);

            MenuItem dotToday = new MenuItem { Header = "dot 额度：设今天 24:00 刷新（即明日 0 点）" };
            dotToday.Click += delegate
            {
                QuotaItem item = _settings.GetItem(QuotaKinds.Dot);
                item.SetTargetLocal(DateTime.Today.AddDays(1));
                item.LastNotifiedTargetTicks = 0;
                SaveSettings();
                RefreshCountdowns(true);
            };
            cm.Items.Add(dotToday);
            cm.Items.Add(new Separator());

            _miCompact = new MenuItem { Header = "迷你横条模式", IsCheckable = true };
            _miCompact.Click += delegate { SetCompactMode(!_settings.Compact, true); };
            cm.Items.Add(_miCompact);

            _miTopmost = new MenuItem { Header = "窗口置顶", IsCheckable = true };
            _miTopmost.Click += delegate { ToggleTopmost(); };
            cm.Items.Add(_miTopmost);

            _miClickThrough = new MenuItem { Header = "锁定鼠标穿透（从托盘恢复）", IsCheckable = true };
            _miClickThrough.Click += delegate { ToggleClickThrough(); };
            cm.Items.Add(_miClickThrough);

            _miStartup = new MenuItem { Header = "开机自动启动", IsCheckable = true };
            _miStartup.Click += delegate
            {
                try { StartupHelper.SetEnabled(_miStartup.IsChecked, _exePath); } catch { }
            };
            cm.Items.Add(_miStartup);

            MenuItem syncCodex = new MenuItem { Header = "一键同步 Codex 刷新时间（5h + 周）" };
            syncCodex.Click += delegate { SyncFromCodex(); };
            cm.Items.Add(syncCodex);
            MenuItem codexDirItem = new MenuItem { Header = "选择 Codex 目录…" };
            codexDirItem.Click += delegate { ChooseCodexDir(true); };
            cm.Items.Add(codexDirItem);

            MenuItem center = new MenuItem { Header = "回到屏幕右下角" };
            center.Click += delegate { MoveToBottomRight(); };
            cm.Items.Add(center);

            cm.Items.Add(new Separator());
            MenuItem exit = new MenuItem { Header = "退出小组件" };
            exit.Click += delegate { ExitApp(); };
            cm.Items.Add(exit);

            _win.ContextMenu = cm;
        }

        private void SyncContextChecks()
        {
            _miCompact.IsChecked = _settings.Compact;
            _miTopmost.IsChecked = _settings.Topmost;
            _miClickThrough.IsChecked = _clickThrough;
            _miStartup.IsChecked = StartupHelper.IsEnabled();
        }

        private void ToggleClickThrough()
        {
            SetClickThrough(!_clickThrough);
        }

        private void SetClickThrough(bool enable)
        {
            if (_hwnd == IntPtr.Zero) return;
            _clickThrough = enable;
            long ex = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            if (enable) ex |= NativeMethods.WS_EX_TRANSPARENT;
            else ex &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
            NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED);

            if (enable)
            {
                ShowBalloon("已锁定鼠标穿透", "点击将穿透小组件。需要恢复时，右键系统托盘图标取消勾选即可。", System.Windows.Forms.ToolTipIcon.Info);
            }
        }

        private void BuildTrayIcon()
        {
            _tray = new NotifyIcon();
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(_exePath);
                _tray.Icon = icon != null ? icon : SystemIcons.Application;
            }
            catch { _tray.Icon = SystemIcons.Application; }
            _tray.Text = "额度刷新倒计时";
            _tray.Visible = true;

            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = new ToolStripProfessionalRenderer(new DarkTrayColorTable());
            _trayMenu.BackColor = System.Drawing.Color.FromArgb(40, 40, 46);
            _trayMenu.ForeColor = System.Drawing.Color.FromArgb(240, 240, 245);
            _trayMenu.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);

            Action<string, string, EventHandler> addItem = delegate(string name, string text, EventHandler onClick)
            {
                ToolStripMenuItem mi = new ToolStripMenuItem(text);
                mi.Name = name;
                mi.BackColor = System.Drawing.Color.FromArgb(40, 40, 46);
                mi.ForeColor = System.Drawing.Color.FromArgb(240, 240, 245);
                mi.Click += onClick;
                _trayMenu.Items.Add(mi);
            };
            Action sep = delegate { _trayMenu.Items.Add(new ToolStripSeparator()); };

            addItem("miShow", "显示 / 隐藏小组件", delegate { ToggleVisibilityFromTray(); });
            sep();
            addItem("miEditFive", "修改 5小时额度", delegate { OpenEditor(QuotaKinds.FiveHour); });
            addItem("miEditWeek", "修改 周额度", delegate { OpenEditor(QuotaKinds.Weekly); });
            addItem("miEditDot", "修改 dot 额度", delegate { OpenEditor(QuotaKinds.Dot); });
            addItem("miSyncCodex", "一键同步 Codex 额度（5h+周）", delegate { SyncFromCodex(); });
            sep();
            addItem("miCompactTray", "迷你横条模式", delegate { SetCompactMode(!_settings.Compact, true); });
            addItem("miTopmostTray", "窗口置顶", delegate { ToggleTopmost(); });
            addItem("miClickThrough", "锁定鼠标穿透（点此恢复）", delegate { SetClickThrough(false); });
            addItem("miStartup", "开机自动启动", delegate(object s, EventArgs e)
            {
                ToolStripMenuItem mi = (ToolStripMenuItem)s;
                try { StartupHelper.SetEnabled(mi.Checked, _exePath); } catch { }
            });
            addItem("miPos", "回到屏幕右下角", delegate
            {
                ShowAndActivate();
                MoveToBottomRight();
            });
            sep();
            addItem("miExit", "退出", delegate { ExitApp(); });

            _trayMenu.Opening += delegate
            {
                ((ToolStripMenuItem)_trayMenu.Items["miCompactTray"]).Checked = _settings.Compact;
                ((ToolStripMenuItem)_trayMenu.Items["miTopmostTray"]).Checked = _settings.Topmost;
                ((ToolStripMenuItem)_trayMenu.Items["miClickThrough"]).Checked = _clickThrough;
                ((ToolStripMenuItem)_trayMenu.Items["miStartup"]).Checked = StartupHelper.IsEnabled();
                // 鼠标穿透开启时禁用其他点击项提示清晰
            };

            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { ToggleVisibilityFromTray(); };
        }

        private void ShowBalloon(string title, string text, System.Windows.Forms.ToolTipIcon icon)
        {
            try
            {
                if (_tray == null || !_tray.Visible) return;
                _tray.BalloonTipTitle = title;
                _tray.BalloonTipText = text;
                _tray.BalloonTipIcon = icon;
                _tray.ShowBalloonTip(5000);
            }
            catch { }
        }

        public void ShowAndActivate()
        {
            if (_clickThrough) SetClickThrough(false);
            if (!_win.IsVisible) _win.Show();
            _win.WindowState = WindowState.Normal;
            ClampToNearestMonitor();
            _win.Activate();
            _win.Topmost = true;
            _win.Dispatcher.BeginInvoke(new Action(delegate { _win.Topmost = _settings.Topmost; }), DispatcherPriority.Background);
            if (_frosted != null) _frosted.ScheduleInitial();
        }

        private void ToggleVisibilityFromTray()
        {
            if (_win.IsVisible && _win.IsActive) _win.Hide();
            else ShowAndActivate();
        }

        private void HideToTray()
        {
            _win.Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                ShowBalloon("额度刷新小组件仍在运行", "倒计时继续在系统托盘计时。双击托盘图标可重新显示，右键可退出。", System.Windows.Forms.ToolTipIcon.Info);
            }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_exitRequested)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            SaveSettings();
            _timer.Stop();
            if (_codexAutoTimer != null) _codexAutoTimer.Stop();
            if (_codexStartTimer != null) _codexStartTimer.Stop();
            if (_frosted != null) { _frosted.Dispose(); _frosted = null; }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
        }

        public void ExitApp()
        {
            _exitRequested = true;
            SaveSettings();
            _win.Close();
            Application.Current.Shutdown();
        }

        private void OnLocationChanged(object sender, EventArgs e)
        {
            if (_frosted != null)
            {
                _frosted.RequestRefresh(true);
                _frosted.ScheduleInitial();
            }
        }

        #endregion

        #region Countdown render & reminders

        private void OnTimerTick(object sender, EventArgs e)
        {
            RefreshCountdowns(false);
        }

        public void RefreshCountdowns(bool forceSave)
        {
            DateTime now = DateTime.Now;
            long nowUtcTicks = now.ToUniversalTime().Ticks;
            bool dirty = forceSave;

            foreach (QuotaItem item in _settings.Items)
            {
                bool shouldNotify;
                int changed = CountdownEngine.Tick(item, now, out shouldNotify);
                if (changed != 0 || shouldNotify)
                {
                    dirty = true;
                    if (shouldNotify)
                    {
                        FireResetNotification(item, now);
                    }
                }
            }

            Txt("SubtitleNow").Text = now.ToString("M月d日 ", CultureInfo.InvariantCulture)
                + TimeInputParser.NextWeekdayLabel((int)now.DayOfWeek)
                + now.ToString("  HH:mm", CultureInfo.InvariantCulture);

            RenderItem(QuotaKinds.FiveHour, now, nowUtcTicks);
            RenderItem(QuotaKinds.Weekly, now, nowUtcTicks);
            RenderItem(QuotaKinds.Dot, now, nowUtcTicks);

            if (dirty) SaveSettings();
        }

        private void FireResetNotification(QuotaItem item, DateTime now)
        {
            string title = QuotaKinds.TitleOf(item.Id) + " 已刷新";
            string body;
            if (item.AutoAdvance)
            {
                body = "已进入下一周期，下次刷新：" + TimeInputParser.FormatSmartDateTime(item.GetTargetLocal(), now);
            }
            else
            {
                body = "倒计时结束，额度已可刷新。点击卡片可重新填入刷新时间。";
            }
            ShowBalloon(title, body, System.Windows.Forms.ToolTipIcon.Info);
            if (_settings.SoundEnabled)
            {
                try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
            }
        }

        private void RenderItem(string id, DateTime now, long nowUtcTicks)
        {
            QuotaItem item = _settings.GetItem(id);
            long remSec = (item.TargetUtcTicks - nowUtcTicks) / TimeSpan.TicksPerSecond;
            if (item.TargetUtcTicks - nowUtcTicks < 0) remSec = 0;
            else if ((item.TargetUtcTicks - nowUtcTicks) % TimeSpan.TicksPerSecond > 0) remSec += 1;
            if (remSec < 0) remSec = 0;

            bool expired = item.TargetUtcTicks <= nowUtcTicks;
            string suffix = id == QuotaKinds.FiveHour ? "Five" : (id == QuotaKinds.Weekly ? "Week" : "Dot");
            TextBlock cd = Txt("Cd" + suffix);
            cd.Text = TimeInputParser.FormatCountdown(remSec, true);
            cd.FontSize = 22;

            TextBlock info = Txt("Info" + suffix);
            info.Text = expired ? "额度已刷新 · 点击重开" : (TimeInputParser.FormatCardInfo(item, now) + (id == QuotaKinds.Dot ? " · 手动填写" : ""));
            DateTime targetLocal = item.GetTargetLocal();
            info.ToolTip = (id == QuotaKinds.Dot ? "dot 额度无法自动获取，时间需手动填写\n" : "")
                + "下次刷新：" + targetLocal.ToString("yyyy-MM-dd HH:mm:ss")
                + "（" + TimeInputParser.NextWeekdayLabel((int)targetLocal.DayOfWeek) + "）";

            Button badge = Btn("Badge" + suffix);
            badge.Visibility = expired ? Visibility.Visible : Visibility.Collapsed;

            double period = QuotaKinds.PeriodSeconds(id);
            double ratio = Math.Max(0.0, Math.Min(1.0, remSec / period));
            Path ring = PathOf("Ring" + suffix);
            ring.Data = CreateRingGeometry(new Point(21, 21), 17.4, ratio);

            TextBlock pctText = Txt("QuotaPct" + suffix);
            Grid ringHost = Find<Grid>("RingHost" + suffix);
            if (item.QuotaRemainingPercent.HasValue)
            {
                double qp = Math.Max(0.0, Math.Min(100.0, item.QuotaRemainingPercent.Value));
                ring.Data = CreateRingGeometry(new Point(21, 21), 17.4, qp / 100.0);
                string pctStr = qp.ToString("0") + "%";
                pctText.Text = pctStr;
                pctText.FontSize = pctStr.Length >= 4 ? 9.0 : 10.5;
                pctText.Visibility = Visibility.Visible;
                DateTime dataTime = item.QuotaPercentEventTicks > 0 ? new DateTime(item.QuotaPercentEventTicks, DateTimeKind.Utc).ToLocalTime() : DateTime.Now;
                ringHost.ToolTip = "剩余额度 " + qp.ToString("0.##") + "%（已用 " + (100 - qp).ToString("0.##") + "%，来自 Codex）\n数据记录时间：" + dataTime.ToString("MM-dd HH:mm") + "\n右侧圆环与数字均表示额度，非时间进度";
            }
            else
            {
                pctText.Text = "";
                pctText.Visibility = Visibility.Collapsed;
                ringHost.ToolTip = "圆环表示当前周期剩余时间比例（未读取到额度百分比）";
            }

            TextBlock miniCd = Txt("MiniCd" + suffix);
            miniCd.Text = TimeInputParser.FormatCountdown(remSec, true);
            miniCd.FontSize = 15;
            TextBlock miniPct = Txt("MiniPct" + suffix);
            if (item.QuotaRemainingPercent.HasValue)
            {
                miniPct.Text = Math.Round(item.QuotaRemainingPercent.Value) + "%";
                miniPct.Visibility = Visibility.Visible;
            }
            else
            {
                miniPct.Text = "";
                miniPct.Visibility = Visibility.Collapsed;
            }
        }

        private Geometry CreateRingGeometry(Point center, double radius, double fraction)
        {
            if (fraction <= 0.0005) return Geometry.Empty;

            PathGeometry geo = new PathGeometry();
            Point start = new Point(center.X, center.Y - radius);
            PathFigure figure = new PathFigure { StartPoint = start, IsClosed = fraction >= 0.9995 };

            if (fraction >= 0.9995)
            {
                figure.Segments.Add(new ArcSegment(new Point(center.X, center.Y + radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
                figure.Segments.Add(new ArcSegment(new Point(center.X, center.Y - radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
            }
            else
            {
                double sweep = 360.0 * fraction;
                double rad = (-90.0 + sweep) * Math.PI / 180.0;
                Point end = new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
                figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, sweep > 180.0, SweepDirection.Clockwise, true));
            }
            geo.Figures.Add(figure);
            return geo;
        }

        #endregion
    }
}
