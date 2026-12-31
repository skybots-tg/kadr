using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.UI
{
    /// <summary>An on/off button with a caption: bright while on, dim with a crossed-out icon while off.</summary>
    public sealed class ToggleChip : Border
    {
        readonly string _on, _off, _text;
        readonly ContentControl _icon = new() { Focusable = false, IsHitTestVisible = false };
        readonly TextBlock _label;
        bool _value, _hover;
        DispatcherTimer _notice;
        /// <summary>Asked before the change: return false to leave the button as it is.</summary>
        public Func<bool, bool> Changing;

        public ToggleChip(string text, string iconOn, string iconOff, string tip, bool value)
        {
            _on = iconOn; _off = iconOff; _text = text; _value = value;
            Height = 32; CornerRadius = new CornerRadius(8); Margin = new Thickness(2, 0, 2, 0); Padding = new Thickness(9, 0, 11, 0);
            ToolTip = tip;
            ToolTipService.SetInitialShowDelay(this, 500);
            ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Top);
            ToolTipService.SetVerticalOffset(this, -4);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _label = new TextBlock { FontSize = 12.5, FontFamily = KFonts.Family, FontWeight = FontWeights.Medium, Margin = new Thickness(6, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(_icon);
            row.Children.Add(_label);
            Child = row;
            MouseEnter += (_, _) => { _hover = true; Update(); };
            MouseLeave += (_, _) => { _hover = false; Update(); };
            MouseLeftButtonDown += (_, e) => e.Handled = true;
            MouseLeftButtonUp += (_, e) => { e.Handled = true; Toggle(); };
            Update();
        }

        public bool Value => _value;

        public void Toggle()
        {
            if (Changing != null && !Changing(!_value)) return;
            _value = !_value;
            Update();
        }

        /// <summary>Say something in place of the caption for a moment.</summary>
        public void Say(string text)
        {
            _label.Text = text;
            _notice?.Stop();
            _notice = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            _notice.Tick += (_, _) => { _notice.Stop(); _label.Text = _text; };
            _notice.Start();
        }

        void Update()
        {
            var ink = _value ? Icons.Ink : Theme.Muted;
            _icon.Content = Icons.Make(_value ? _on : _off, 16, ink, 1.8);
            _label.Foreground = ink;
            if (_notice is not { IsEnabled: true }) _label.Text = _text;
            Background = _value ? Theme.SegmentOn : _hover ? Theme.Hover : Brushes.Transparent;
        }
    }

    /// <summary>The bar under the area to be filmed: what to hear, and two ways to start, at once or after a countdown.</summary>
    public sealed class RecordPanel
    {
        public static readonly Color Red = Color.FromRgb(255, 59, 48);
        static readonly Color RedHover = Color.FromRgb(255, 94, 85);

        public readonly GlassPanel Panel = new();
        /// <summary>Start filming; true — after a countdown.</summary>
        public event Action<bool> RecordClicked;
        public event Action CloseClicked;

        public RecordPanel()
        {
            var s = Settings.Current;
            var bar = new StackPanel { Orientation = Orientation.Horizontal };

            var system = new ToggleChip(L.T("Звук компьютера", "Computer sound"), Icons.Speaker, Icons.SpeakerOff, L.T("Записывать то, что слышно из колонок или наушников", "Record what plays in the speakers or headphones"), s.RecordSystemSound);
            system.Changing = v => { s.RecordSystemSound = v; return true; };
            bar.Children.Add(system);

            var mic = new ToggleChip(L.T("Микрофон", "Microphone"), Icons.Mic, Icons.MicOff, L.T("Записывать ваш голос", "Record your voice"), s.RecordMicrophone);
            mic.Changing = v =>
            {
                if (v && !Record.SoundCapture.AnyMicrophone()) { mic.Say(L.T("Микрофон не найден", "No microphone found")); return false; }
                s.RecordMicrophone = v;
                return true;
            };
            bar.Children.Add(mic);

            // the switches end here, the buttons begin: the countdown is a second way to start, not a setting
            bar.Children.Add(new Rectangle { Width = 1, Height = 18, Fill = Theme.Divider, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });

            var later = StartButton(Icons.Make(Icons.Timer, 16, Icons.Ink, 1.8), L.T("Отсчёт 3 с", "3 s countdown"), 12.5, Brushes.Transparent, Theme.Hover,
                L.T("Начать запись через три секунды, чтобы успеть приготовиться", "Start recording in three seconds, with time to get ready"), countdown: true);
            later.BorderBrush = Theme.SegmentOn;
            later.BorderThickness = new Thickness(1);
            later.Padding = new Thickness(9, 0, 11, 0);
            later.Margin = new Thickness(2, 0, 2, 0);
            bar.Children.Add(later);

            var now = StartButton(new Ellipse { Width = 10, Height = 10, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center }, L.T("Записать", "Record"), 13, new SolidColorBrush(Red), new SolidColorBrush(RedHover),
                L.T("Начать запись сразу — Enter", "Start recording at once — Enter"), countdown: false);
            now.MinWidth = 112;
            now.Margin = new Thickness(6, 0, 2, 0);
            bar.Children.Add(now);

            var close = new ToolButton(Icons.Make(Icons.Close, 16), L.T("Отмена — Esc", "Cancel — Esc"));
            close.Click += () => CloseClicked?.Invoke();
            bar.Children.Add(close);
            Panel.Content.Child = bar;
        }

        Border StartButton(UIElement icon, string text, double size, Brush fill, Brush hover, string tip, bool countdown)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text = text, Foreground = Brushes.White, FontSize = size, FontWeight = FontWeights.SemiBold, Margin = new Thickness(countdown ? 6 : 8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, FontFamily = KFonts.Family });
            var b = new Border { Child = row, Height = 32, CornerRadius = new CornerRadius(8), Background = fill, ToolTip = tip };
            b.MouseEnter += (_, _) => b.Background = hover;
            b.MouseLeave += (_, _) => b.Background = fill;
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; RecordClicked?.Invoke(countdown); };
            return b;
        }
    }
}
