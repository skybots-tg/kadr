using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Kadr.UI
{
    /// <summary>Small "you have unsaved markup" question in the app's own style.</summary>
    public sealed class ConfirmWindow : DarkWindow
    {
        public enum Answer { Cancel, Keep, Discard }
        public Answer Result { get; private set; } = Answer.Cancel;

        public ConfirmWindow(string title, string text, string keep, string discard, string cancel)
        {
            Title = title;
            Width = 420; SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var root = new StackPanel { Margin = new Thickness(26, 20, 26, 22) };
            root.Children.Add(Text(title, 17, weight: FontWeights.SemiBold));
            var sub = Text(text, 13, dim: true);
            sub.Margin = new Thickness(0, 6, 0, 0);
            root.Children.Add(sub);

            var row = new Grid { Margin = new Thickness(0, 20, 0, 0) };
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(Button(discard, Answer.Discard, primary: false, HorizontalAlignment.Left));
            right.Children.Add(Button(cancel, Answer.Cancel, primary: false));
            right.Children.Add(Button(keep, Answer.Keep, primary: true));
            row.Children.Add(right);
            root.Children.Add(row);
            Content = root;

            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Enter) { Result = Answer.Keep; Close(); }
            };
        }

        PillButton Button(string text, Answer a, bool primary, HorizontalAlignment align = HorizontalAlignment.Right)
        {
            var b = new PillButton(text, primary)
            {
                Padding = new Thickness(16, 7, 16, 8), HorizontalAlignment = align,
                Margin = align == HorizontalAlignment.Left ? new Thickness(0) : new Thickness(8, 0, 0, 0),
            };
            b.Click += () => { Result = a; Close(); };
            return b;
        }
    }
}
