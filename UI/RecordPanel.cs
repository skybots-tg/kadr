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

    /// <summary>The bar under the area to be filmed: what to hear, whether to count down, and the button that starts it.</summary>
    public sealed class RecordPanel
    {
        public static readonly Color Red = Color.FromRgb(255, 59, 48);
        static readonly Color RedHover = Color.FromRgb(255, 94, 85);

        public readonly GlassPanel Panel = new();
        public event Action RecordClicked, CloseClicked;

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

            var count = new ToggleChip(L.T("Отсчёт 3 с", "3 s countdown"), Icons.Timer, Icons.Timer, L.T("Время приготовиться: запись начнётся через три секунды", "Time to get ready: filming starts in three seconds"), s.RecordCountdown);
            count.Changing = v => { s.RecordCountdown = v; return true; };
            bar.Children.Add(count);

            var go = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            go.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            go.Children.Add(new TextBlock { Text = L.T("Записать", "Record"), Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, FontFamily = KFonts.Family });
            var start = new Border { Child = go, Height = 32, MinWidth = 112, CornerRadius = new CornerRadius(8), Margin = new Thickness(8, 0, 2, 0), Background = new SolidColorBrush(Red), ToolTip = L.T("Начать запись — Enter", "Start recording — Enter") };
            start.MouseEnter += (_, _) => start.Background = new SolidColorBrush(RedHover);
            start.MouseLeave += (_, _) => start.Background = new SolidColorBrush(Red);
            start.MouseLeftButtonDown += (_, e) => e.Handled = true;
            start.MouseLeftButtonUp += (_, e) => { e.Handled = true; RecordClicked?.Invoke(); };
            bar.Children.Add(start);

            var close = new ToolButton(Icons.Make(Icons.Close, 16), L.T("Отмена — Esc", "Cancel — Esc"));
            close.Click += () => CloseClicked?.Invoke();
            bar.Children.Add(close);
            Panel.Content.Child = bar;
        }
    }
}
