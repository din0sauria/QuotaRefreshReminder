using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Color = System.Drawing.Color;
using Image = System.Windows.Controls.Image;

namespace QuotaRefreshReminder
{
    /// <summary>
    /// 独立磨砂玻璃引擎：
    /// 使用 SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE) 在抓屏瞬间排除本窗口，
    /// 截取窗口正下方真实桌面内容，做可分离三次盒式模糊（近似高斯）+ iOS 色罩着色，
    /// 再烘焙圆角透明边缘后交给 WPF 每像素透明窗口显示。
    /// 不依赖系统“透明效果”开关（EnableTransparency），不修改用户全局设置。
    /// </summary>
    internal class FrostedGlassService
    {
        private const uint WDA_NONE = 0x00000000;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private readonly Window _win;
        private readonly Image _target;
        private readonly Func<int> _getAlphaSetting;
        private readonly Func<bool> _getDarkTheme;

        private readonly DispatcherTimer _periodicTimer;
        private readonly DispatcherTimer _retryTimer;
        private readonly object _sync = new object();
        private IntPtr _hwnd;
        private bool _disposed;
        private bool _busy;
        private bool _pendingScreenCapture;
        private DateTime _lastCaptureUtc = DateTime.MinValue;
        private Bitmap _cachedRaw;

        public FrostedGlassService(Window win, IntPtr hwnd, Image target, Func<int> getAlpha, Func<bool> getDark)
        {
            _win = win;
            _hwnd = hwnd;
            _target = target;
            _getAlphaSetting = getAlpha;
            _getDarkTheme = getDark;

            _periodicTimer = new DispatcherTimer(DispatcherPriority.Background);
            _periodicTimer.Interval = TimeSpan.FromMilliseconds(1600);
            _periodicTimer.Tick += delegate { RequestRefresh(true); };

            _retryTimer = new DispatcherTimer(DispatcherPriority.Background);
            _retryTimer.Interval = TimeSpan.FromMilliseconds(450);
            _retryTimer.Tick += delegate
            {
                if (_disposed || !_win.IsVisible) { _retryTimer.Stop(); return; }
                if (!_busy)
                {
                    _retryTimer.Stop();
                    RequestRefresh(true);
                }
            };
        }

        public void Start()
        {
            _periodicTimer.Start();
            ScheduleInitial();
        }

        public void ScheduleInitial()
        {
            if (_disposed) return;
            _retryTimer.Stop();
            _retryTimer.Start();
        }

        /// <summary>仅更新着色/模糊浓度，复用已缓存的桌面原图，不抓屏。</summary>
        public void RefreshTint()
        {
            if (_disposed || !_win.IsVisible) return;
            RequestRefresh(false);
        }

        /// <summary>窗口移动或尺寸变化后请求更新背景模糊。</summary>
        public void RequestRefresh(bool captureScreen)
        {
            if (_disposed || !_win.IsVisible) return;
            if (!captureScreen)
            {
                lock (_sync) { if (_cachedRaw == null) captureScreen = true; }
            }
            if (captureScreen)
            {
                double minIntervalMs = 380;
                if ((DateTime.UtcNow - _lastCaptureUtc).TotalMilliseconds < minIntervalMs) return;
                _lastCaptureUtc = DateTime.UtcNow;
            }

            QueueWork(captureScreen);
        }

        public void ForceImmediateCapture()
        {
            if (_disposed || !_win.IsVisible) return;
            _lastCaptureUtc = DateTime.MinValue;
            RequestRefresh(true);
        }

        /// <summary>窗口尺寸变化时立即用缓存原图按新窗口尺寸重绘（不立刻切抓屏标志，避免与窗口缩放同帧触发 DWM 重排）。</summary>
        public void RefreshSizeImmediate()
        {
            if (_disposed || !_win.IsVisible) return;
            QueueWork(false);
        }

        private void QueueWork(bool captureScreen)
        {
            lock (_sync)
            {
                if (_disposed) return;
                if (_busy)
                {
                    if (captureScreen) _pendingScreenCapture = true;
                    return;
                }
                _busy = true;
            }

            IntPtr hwnd = _hwnd;
            bool isDark = _getDarkTheme();
            int alphaSetting = Math.Max(20, Math.Min(255, _getAlphaSetting()));
            double scale = 1.0;
            PresentationSource ps = PresentationSource.FromVisual(_win);
            if (ps != null && ps.CompositionTarget != null) scale = ps.CompositionTarget.TransformToDevice.M11;
            double radiusDips = 24.0;
            double scaleForOut = scale;
            RECT outRect;
            int outW = (GetWindowRect(hwnd, out outRect) && outRect.Right - outRect.Left > 16) ? (outRect.Right - outRect.Left) : 0;
            int outH = (outW > 0) ? (outRect.Bottom - outRect.Top) : 0;

            ThreadPool.QueueUserWorkItem(delegate(object unused)
            {
                bool nextScreenCapture = captureScreen;
                while (true)
                {
                    try
                    {
                        bool shouldCapture = nextScreenCapture;
                        nextScreenCapture = false;
                        Bitmap rawToUse = null;
                        Bitmap newRaw = null;

                        if (shouldCapture)
                        {
                            RECT rc;
                            if (GetWindowRect(hwnd, out rc) && rc.Right - rc.Left > 16 && rc.Bottom - rc.Top > 16)
                            {
                                int w = rc.Right - rc.Left;
                                int h = rc.Bottom - rc.Top;
                                try
                                {
                                    SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
                                    Thread.Sleep(95); // 让 DWM 完成 1-2 帧合成，把本窗口从捕获流中剔除
                                    newRaw = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                                    using (Graphics g = Graphics.FromImage(newRaw))
                                    {
                                        g.CopyFromScreen(rc.Left, rc.Top, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
                                    }
                                }
                                catch
                                {
                                    if (newRaw != null) { newRaw.Dispose(); newRaw = null; }
                                }
                                finally
                                {
                                    SetWindowDisplayAffinity(hwnd, WDA_NONE);
                                }
                            }
                        }

                        Bitmap finished = null;
                        try
                        {
                            lock (_sync)
                            {
                                if (_disposed) { if (newRaw != null) newRaw.Dispose(); return; }
                                if (newRaw != null)
                                {
                                    if (_cachedRaw != null) _cachedRaw.Dispose();
                                    _cachedRaw = newRaw;
                                    newRaw = null;
                                }
                                if (_cachedRaw != null) rawToUse = (Bitmap)_cachedRaw.Clone();
                            }
                            if (rawToUse != null)
                            {
                                finished = BuildFrostedBitmap(rawToUse, isDark, alphaSetting, radiusDips * scaleForOut, outW, outH);
                            }
                        }
                        finally
                        {
                            if (newRaw != null) newRaw.Dispose();
                            if (rawToUse != null) rawToUse.Dispose();
                        }

                        if (finished != null)
                        {
                            BitmapSource src = null;
                            try { src = ConvertToBitmapSource(finished); }
                            catch { }
                            finally { finished.Dispose(); }

                            if (src != null && !_disposed)
                            {
                                _target.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(delegate
                                {
                                    if (!_disposed && _target != null) _target.Source = src;
                                }));
                            }
                        }
                    }
                    catch { }

                    lock (_sync)
                    {
                        if (_disposed)
                        {
                            _busy = false;
                            return;
                        }
                        if (_pendingScreenCapture)
                        {
                            _pendingScreenCapture = false;
                            nextScreenCapture = true;
                            // 合并到下一轮后台循环，不另开线程
                        }
                        else
                        {
                            _busy = false;
                            return;
                        }
                    }
                }
            }, null);
        }

        private static BitmapSource ConvertToBitmapSource(Bitmap bmp)
        {
            BitmapData bd = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = bd.Stride;
                byte[] bytes = new byte[stride * bmp.Height];
                Marshal.Copy(bd.Scan0, bytes, 0, bytes.Length);
                BitmapSource src = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Pbgra32, null, bytes, stride);
                src.Freeze();
                return src;
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static Bitmap BuildFrostedBitmap(Bitmap src, bool dark, int alphaSetting, double radiusPx, int outW, int outH)
        {
            if (outW < 16) outW = src.Width;
            if (outH < 16) outH = src.Height;
            int sw = Math.Max(4, src.Width / 3);
            int sh = Math.Max(4, src.Height / 3);
            Bitmap small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(src, new System.Drawing.Rectangle(0, 0, sw, sh));
            }

            int len = sw * sh;
            int[] r = new int[len], gc = new int[len], b = new int[len];
            BitmapData sbd = small.LockBits(new System.Drawing.Rectangle(0, 0, sw, sh), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            byte[] raw = new byte[len * 4];
            Marshal.Copy(sbd.Scan0, raw, 0, raw.Length);
            small.UnlockBits(sbd);
            small.Dispose();

            for (int i = 0, p = 0; i < len; i++, p += 4) { b[i] = raw[p]; gc[i] = raw[p + 1]; r[i] = raw[p + 2]; }
            int[] rt = new int[len], gt = new int[len], bt = new int[len];
            int radius = Math.Max(2, (int)(Math.Min(src.Width, src.Height) / 30.0));

            for (int pass = 0; pass < 3; pass++)
            {
                for (int y = 0; y < sh; y++)
                {
                    int row = y * sw;
                    int sr = 0, sg = 0, sb = 0, cnt = 0;
                    for (int x = -radius; x <= radius; x++)
                    {
                        int xx = x < 0 ? 0 : (x >= sw ? sw - 1 : x);
                        sr += r[row + xx]; sg += gc[row + xx]; sb += b[row + xx]; cnt++;
                    }
                    for (int x = 0; x < sw; x++)
                    {
                        rt[row + x] = sr / cnt; gt[row + x] = sg / cnt; bt[row + x] = sb / cnt;
                        int xa = x + radius + 1 >= sw ? sw - 1 : x + radius + 1;
                        int xs = x - radius < 0 ? 0 : x - radius;
                        sr += r[row + xa] - r[row + xs];
                        sg += gc[row + xa] - gc[row + xs];
                        sb += b[row + xa] - b[row + xs];
                    }
                }
                for (int x = 0; x < sw; x++)
                {
                    int sr = 0, sg = 0, sb = 0, cnt = 0;
                    for (int y = -radius; y <= radius; y++)
                    {
                        int yy = y < 0 ? 0 : (y >= sh ? sh - 1 : y);
                        int idx = yy * sw + x;
                        sr += rt[idx]; sg += gt[idx]; sb += bt[idx]; cnt++;
                    }
                    for (int y = 0; y < sh; y++)
                    {
                        int idx = y * sw + x;
                        r[idx] = sr / cnt; gc[idx] = sg / cnt; b[idx] = sb / cnt;
                        int ya = y + radius + 1 >= sh ? sh - 1 : y + radius + 1;
                        int ys = y - radius < 0 ? 0 : y - radius;
                        sr += rt[ya * sw + x] - rt[ys * sw + x];
                        sg += gt[ya * sw + x] - gt[ys * sw + x];
                        sb += bt[ya * sw + x] - bt[ys * sw + x];
                    }
                }
            }

            // 生成小尺寸着色图，再用高质量双线性放大，速度极快且天然平滑
            Bitmap smallTint = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb);
            BitmapData tbd = smallTint.LockBits(new System.Drawing.Rectangle(0, 0, sw, sh), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            byte[] tbytes = new byte[len * 4];
            double tintAlpha = dark ? (alphaSetting / 255.0 * 0.86) : (alphaSetting / 255.0 * 0.80);
            byte tr = dark ? (byte)20 : (byte)248, tg = dark ? (byte)22 : (byte)248, tb = dark ? (byte)30 : (byte)253;
            // 轻微提升饱和度，让模糊透色更有 iOS 质感
            double sat = dark ? 1.22 : 1.10;

            for (int i = 0, p = 0; i < len; i++, p += 4)
            {
                double br = b[i], gg = gc[i], rr = r[i];
                double avg = (rr + gg + br) / 3.0;
                rr = avg + (rr - avg) * sat;
                gg = avg + (gg - avg) * sat;
                br = avg + (br - avg) * sat;
                rr = rr * (1 - tintAlpha) + tr * tintAlpha;
                gg = gg * (1 - tintAlpha) + tg * tintAlpha;
                br = br * (1 - tintAlpha) + tb * tintAlpha;
                tbytes[p] = (byte)Math.Max(0, Math.Min(255, (int)br));
                tbytes[p + 1] = (byte)Math.Max(0, Math.Min(255, (int)gg));
                tbytes[p + 2] = (byte)Math.Max(0, Math.Min(255, (int)rr));
                tbytes[p + 3] = 255;
            }
            Marshal.Copy(tbytes, 0, tbd.Scan0, tbytes.Length);
            smallTint.UnlockBits(tbd);

            Bitmap full = new Bitmap(outW, outH, PixelFormat.Format32bppPArgb);
            using (Graphics gf = Graphics.FromImage(full))
            {
                gf.InterpolationMode = InterpolationMode.Bicubic;
                gf.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gf.DrawImage(smallTint, new System.Drawing.Rectangle(0, 0, full.Width, full.Height));
            }
            smallTint.Dispose();

            // 圆角透明边缘烘焙（预乘 Alpha）
            Bitmap rounded = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppPArgb);
            using (Graphics gr = Graphics.FromImage(rounded))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gr.Clear(Color.Transparent);
                int rad = Math.Max(4, Math.Min(full.Width / 2, (int)Math.Round(radiusPx)));
                int d = rad * 2;
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddArc(0, 0, d, d, 180, 90);
                    gp.AddArc(full.Width - d - 1, 0, d, d, 270, 90);
                    gp.AddArc(full.Width - d - 1, full.Height - d - 1, d, d, 0, 90);
                    gp.AddArc(0, full.Height - d - 1, d, d, 90, 90);
                    gp.CloseFigure();
                    using (TextureBrush tbBrush = new TextureBrush(full)) gr.FillPath(tbBrush, gp);
                }
            }
            full.Dispose();
            return rounded;
        }

        public void Dispose()
        {
            _disposed = true;
            try { _periodicTimer.Stop(); } catch { }
            try { _retryTimer.Stop(); } catch { }
            lock (_sync)
            {
                if (_cachedRaw != null) { _cachedRaw.Dispose(); _cachedRaw = null; }
            }
        }
    }
}
