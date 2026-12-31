using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Kadr.Core;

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
            Height = 36; CornerRadius = new CornerRadius(18); Padding = new Thickness(10, 0, 13, 0);
            ToolButton.Tip(this, tip);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _label = Theme.Label(text);
            _label.Margin = new Thickness(7, 0, 0, 1);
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
            _icon.Content = Icons.Make(_value ? _on : _off, 19, ink, 1.6);
            _label.Foreground = ink;
            if (_notice is not { IsEnabled: true }) _label.Text = _text;
            Background = _value ? Theme.On : _hover ? Theme.Hover : Brushes.Transparent;
        }
    }

    /// <summary>The bar under the area to be filmed: what to hear, and two ways to start, at once or after a countdown.</summary>
    public sealed class RecordPanel
    {
        public readonly GlassRow Panel = new();
        /// <summary>Start filming; true — after a countdown.</summary>
        public event Action<bool> RecordClicked;
        public event Action CloseClicked;

        public RecordPanel()
        {
            var s = Settings.Current;
            var system = new ToggleChip(L.T("Звук компьютера", "Computer sound"), Icons.Speaker, Icons.SpeakerOff, L.T("Записывать то, что слышно из колонок или наушников", "Record what plays in the speakers or headphones"), s.RecordSystemSound);
            system.Changing = v => { s.RecordSystemSound = v; return true; };

            var mic = new ToggleChip(L.T("Микрофон", "Microphone"), Icons.Mic, Icons.MicOff, L.T("Записывать ваш голос", "Record your voice"), s.RecordMicrophone) { Margin = new Thickness(2, 0, 0, 0) };
            mic.Changing = v =>
            {
                if (v && !Record.SoundCapture.AnyMicrophone()) { mic.Say(L.T("Микрофон не найден", "No microphone found")); return false; }
                s.RecordMicrophone = v;
                return true;
            };
            Panel.Add(system, mic);

            // the switches end here, the buttons begin: the countdown is a second way to start, not a setting
            var caption = Theme.Label(L.T("Через 3 с", "In 3 s"));
            caption.Margin = new Thickness(7, 0, 0, 1);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 12, 0), Children = { Icons.Make(Icons.Timer, 19, null, 1.6), caption } };
            var later = new ToolButton(row, L.T("Начать запись через три секунды, чтобы успеть приготовиться", "Start recording in three seconds, with time to get ready"), double.NaN);
            later.Click += () => RecordClicked?.Invoke(true);
            var now = ToolButton.Main(new Ellipse { Width = 12, Height = 12, Fill = Theme.RedInk, VerticalAlignment = VerticalAlignment.Center }, L.T("Записать", "Record"), L.T("Начать запись сразу — Enter", "Start recording at once — Enter"));
            now.Click += () => RecordClicked?.Invoke(false);
            Panel.Add(later, now);

            var close = new ToolButton(Icons.Tool(Icons.Close), L.T("Отмена — Esc", "Cancel — Esc"));
            close.Click += () => CloseClicked?.Invoke();
            Panel.Add(close);
        }
    }
}
