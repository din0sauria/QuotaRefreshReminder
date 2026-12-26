using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QuotaRefreshReminder
{
    public class ToggleSwitch : Border
    {
        public static readonly DependencyProperty IsOnProperty =
            DependencyProperty.Register("IsOn", typeof(bool), typeof(ToggleSwitch),
                new PropertyMetadata(false, new PropertyChangedCallback(OnIsOnChanged)));

        private readonly Border _track;
        private readonly Border _thumb;

        public bool IsOn
        {
            get { return (bool)GetValue(IsOnProperty); }
            set { SetValue(IsOnProperty, value); }
        }

        public event EventHandler Toggled;

        public ToggleSwitch()
        {
            Width = 40;
            Height = 24;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            VerticalAlignment = VerticalAlignment.Center;

            Grid root = new Grid();
            root.Width = 40;
            root.Height = 24;

            _track = new Border();
            _track.CornerRadius = new CornerRadius(12);
            _track.Background = new SolidColorBrush(Color.FromArgb(90, 142, 142, 150));
            _track.Width = 40;
            _track.Height = 24;
            _track.VerticalAlignment = VerticalAlignment.Center;

            _thumb = new Border();
            _thumb.Width = 20;
            _thumb.Height = 20;
            _thumb.CornerRadius = new CornerRadius(10);
            _thumb.Background = Brushes.White;
            _thumb.HorizontalAlignment = HorizontalAlignment.Left;
            _thumb.VerticalAlignment = VerticalAlignment.Center;
            _thumb.Margin = new Thickness(2, 0, 0, 0);
            _thumb.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 3,
                ShadowDepth = 1,
                Opacity = 0.22,
                Color = Colors.Black
            };

            Grid host = new Grid();
            host.Width = 40;
            host.Height = 24;
            host.Children.Add(_track);
            host.Children.Add(_thumb);
            Child = host;

            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SetIsOnInternal(!IsOn, true);
            };

            UpdateVisual(false);
        }

        private void SetIsOnInternal(bool value, bool notify)
        {
            IsOn = value;
            if (notify && Toggled != null) Toggled(this, EventArgs.Empty);
        }

        private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ToggleSwitch self = (ToggleSwitch)d;
            self.UpdateVisual(true);
        }

        private void UpdateVisual(bool animate)
        {
            double targetLeft = IsOn ? 18 : 2;
            Color targetColor = IsOn ? Color.FromRgb(48, 209, 88) : Color.FromArgb(95, 142, 142, 152);
            if (!animate)
            {
                _thumb.Margin = new Thickness(targetLeft, 0, 0, 0);
                _track.Background = new SolidColorBrush(targetColor);
                return;
            }

            ThicknessAnimation ta = new ThicknessAnimation
            {
                To = new Thickness(targetLeft, 0, 0, 0),
                Duration = new Duration(TimeSpan.FromMilliseconds(170)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            _thumb.BeginAnimation(Border.MarginProperty, ta);

            SolidColorBrush animatedBrush = new SolidColorBrush(_track.Background is SolidColorBrush
                ? ((SolidColorBrush)_track.Background).Color
                : targetColor);
            animatedBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation
            {
                To = targetColor,
                Duration = new Duration(TimeSpan.FromMilliseconds(170))
            });
            _track.Background = animatedBrush;
        }
    }
}
