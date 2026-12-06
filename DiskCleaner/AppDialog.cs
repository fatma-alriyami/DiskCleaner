using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DiskCleaner
{
    internal static class AppDialog
    {
        private static readonly Brush Navy = MakeBrush("#152239");
        private static readonly Brush Muted = MakeBrush("#52647D");
        private static readonly Brush Blue = MakeBrush("#2455CC");
        private static readonly Brush Red = MakeBrush("#A92739");
        private static readonly Brush Outline = MakeBrush("#CBD7EA");

        public static MessageBoxResult Show(
            Window owner,
            string message,
            string title,
            MessageBoxButton buttons,
            MessageBoxImage icon,
            MessageBoxResult defaultResult = MessageBoxResult.None)
        {
            bool confirm = buttons == MessageBoxButton.YesNo;
            bool warning = icon is MessageBoxImage.Warning or MessageBoxImage.Error;

            string action = confirm
                ? title switch
                {
                    "Move to Recycle Bin" => "Move to Recycle Bin",
                    "Confirm temporary file cleanup" => "Delete permanently",
                    _ => "Confirm"
                }
                : "OK";

            return ShowCore(owner, title, message, action, confirm, warning);
        }

        public static MessageBoxResult Show(
            string message,
            string title,
            MessageBoxButton buttons,
            MessageBoxImage icon)
        {
            var app = Application.Current;
            var owner = app.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)
                ?? app.MainWindow;

            return Show(owner, message, title, buttons, icon);
        }

        public static bool ConfirmCleanup(Window owner, string filesLabel, string size)
        {
            return ShowCore(
                owner,
                "Delete temporary files?",
                $"{filesLabel} · {size}\n\nThese files will be permanently deleted.",
                "Delete permanently",
                confirm: true,
                warning: true) == MessageBoxResult.Yes;
        }

        private static MessageBoxResult ShowCore(
            Window? owner, string title, string message, string action,
            bool confirm, bool warning)
        {
            var dialog = new Window
            {
                Title = title,
                Width = 480,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };

            if (owner is { IsVisible: true })
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            var heading = new TextBlock
            {
                Text = title,
                Foreground = Navy,
                FontSize = 23,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };

            var messageText = new TextBlock
            {
                Text = message,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap
            };

            var messageArea = new ScrollViewer
            {
                Content = messageText,
                MaxHeight = 220,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 10, 0, 22)
            };

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var primary = MakeButton(action, warning && confirm ? Red : Blue, Brushes.White);
            primary.IsDefault = !confirm;
            primary.Click += (_, _) => dialog.DialogResult = true;

            Button initialFocus = primary;

            if (confirm)
            {
                var cancel = MakeButton("Cancel", MakeBrush("#F3F6FC"), Navy);
                cancel.BorderBrush = Outline;
                cancel.IsCancel = true;
                cancel.IsDefault = true;
                cancel.Margin = new Thickness(0, 0, 8, 0);
                cancel.Click += (_, _) => dialog.DialogResult = false;
                actions.Children.Add(cancel);
                initialFocus = cancel;
            }

            actions.Children.Add(primary);

            var body = new StackPanel();
            body.Children.Add(heading);
            body.Children.Add(messageArea);
            body.Children.Add(actions);

            dialog.Content = new Border
            {
                Child = body,
                Background = Brushes.White,
                BorderBrush = Outline,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(17),
                Padding = new Thickness(24)
            };

            dialog.Loaded += (_, _) => Keyboard.Focus(initialFocus);
            bool accepted = dialog.ShowDialog() == true;

            return confirm
                ? (accepted ? MessageBoxResult.Yes : MessageBoxResult.No)
                : MessageBoxResult.OK;
        }

        private static Button MakeButton(string label, Brush background, Brush foreground)
        {
            return new Button
            {
                Content = label,
                Background = background,
                Foreground = foreground,
                BorderBrush = background,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 8, 16, 8),
                MinHeight = 40,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
        }

        private static Brush MakeBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}