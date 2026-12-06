using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DiskCleaner
{
    public sealed class StorageOverview : UserControl
    {
        private static readonly Brush Navy = MakeBrush(21, 34, 57);
        private static readonly Brush Muted = MakeBrush(82, 100, 125);
        private static readonly Brush Blue = MakeBrush(36, 85, 204);
        private static readonly Brush Track = MakeBrush(203, 215, 234);

        private readonly TextBlock driveLabel = MakeText("Windows drive", 22, Navy, true);
        private readonly TextBlock availableLabel = MakeText("Reading storage…", 19, Navy);
        private readonly TextBlock usageLabel = MakeText("", 14, Muted);
        private readonly TextBlock updatedLabel = MakeText("", 13, Muted);
        private readonly TextBlock recycleLabel = MakeText("Reading Recycle Bin…", 15, Muted);

        private readonly Grid usageTrack = new()
        {
            Height = 10,
            Margin = new Thickness(0, 12, 0, 10)
        };

        private readonly ColumnDefinition usedColumn = new();
        private readonly ColumnDefinition freeColumn = new();

        public StorageOverview()
        {
            var refresh = MakeButton("Refresh", "ActionButtonStyle", "\uE72C");
            refresh.Click += (_, _) => RefreshStorage();

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
            DockPanel.SetDock(refresh, Dock.Right);
            header.Children.Add(refresh);
            header.Children.Add(MakeText("Storage overview", 32, Navy, true));

            var driveIcon = new System.Windows.Shapes.Path
            {
                Width = 29,
                Height = 22,
                Stretch = Stretch.Uniform,
                Stroke = Blue,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Fill = Brushes.Transparent,
                Data = Geometry.Parse(
        "M 3,12 L 6,5 Q 6.5,4 8,4 H 22 Q 23.5,4 24,5 L 27,12 " +
        "V 18 Q 27,20 25,20 H 5 Q 3,20 3,18 Z " +
        "M 3,12 H 27 M 20,16 H 23"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };

            var driveDetails = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
    {
        driveIcon,
        new StackPanel
        {
            Children = { driveLabel, availableLabel }
        }
    }
            };

            usageLabel.VerticalAlignment = VerticalAlignment.Bottom;
            usageLabel.Margin = new Thickness(0, 6, 0, 0);

            var driveSummary = new WrapPanel();
            driveDetails.Margin = new Thickness(0, 0, 26, 0);
            driveSummary.Children.Add(driveDetails);
            driveSummary.Children.Add(usageLabel);

            ConfigureUsageTrack();

            var driveCard = MakeCard(new StackPanel
            {
                Children = { driveSummary, usageTrack, updatedLabel }
            });

            var openBin = MakeButton("Open Recycle Bin", "SecondaryButtonStyle");
            openBin.Foreground = Blue;
            openBin.HorizontalAlignment = HorizontalAlignment.Left;
            openBin.Margin = new Thickness(0, 12, 0, 0);
            openBin.Click += OpenRecycleBin;

            var binContent = new StackPanel
            {
                Children =
                {
                    MakeText("Recycle Bin", 20, Navy, true),
                    recycleLabel,
                    openBin
                }
            };

            var binCard = MakeCard(MakeIconRow("\uE74D", binContent));
            binCard.HorizontalAlignment = HorizontalAlignment.Left;
            binCard.MinWidth = 255;
            binCard.Margin = new Thickness(0, 16, 0, 0);

            var page = new StackPanel { Margin = new Thickness(4) };
            page.Children.Add(header);
            page.Children.Add(driveCard);
            page.Children.Add(binCard);

            Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = page
            };

            Loaded += (_, _) => RefreshStorage();
        }

        private void ConfigureUsageTrack()
        {
            usageTrack.ColumnDefinitions.Add(usedColumn);
            usageTrack.ColumnDefinitions.Add(freeColumn);

            var background = new Border
            {
                Background = Track,
                CornerRadius = new CornerRadius(5)
            };
            Grid.SetColumnSpan(background, 2);
            usageTrack.Children.Add(background);

            usageTrack.Children.Add(new Border
            {
                Background = Blue,
                CornerRadius = new CornerRadius(5)
            });
        }

        private void RefreshStorage()
        {
            try
            {
                string windowsFolder =
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string? root = Path.GetPathRoot(windowsFolder);

                if (string.IsNullOrEmpty(root))
                    throw new IOException("Windows drive unavailable.");

                var drive = new DriveInfo(root);
                long total = drive.TotalSize;
                long used = Math.Clamp(total - drive.TotalFreeSpace, 0, total);
                double fraction = total > 0 ? (double)used / total : 0;

                driveLabel.Text = $"Windows drive ({drive.Name.TrimEnd('\\')})";
                availableLabel.Text = $"{FormatSize(drive.AvailableFreeSpace)} available";
                usageLabel.Text =
                    $"{FormatSize(used)} used of {FormatSize(total)} ({fraction:P1})";

                usedColumn.Width = new GridLength(fraction, GridUnitType.Star);
                freeColumn.Width = new GridLength(1 - fraction, GridUnitType.Star);
                usageTrack.Visibility = Visibility.Visible;
                updatedLabel.Text = $"Last updated: {DateTime.Now:HH:mm:ss}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                driveLabel.Text = "Windows drive";
                availableLabel.Text = "Storage information unavailable";
                usageLabel.Text = "";
                updatedLabel.Text = "Try refreshing the storage information.";
                usageTrack.Visibility = Visibility.Collapsed;
            }

            var bin = new RecycleBinInfo
            {
                StructureSize = (uint)Marshal.SizeOf<RecycleBinInfo>()
            };

            int result = SHQueryRecycleBinW(null, ref bin);
            recycleLabel.Text = result < 0
                ? "Recycle Bin information unavailable"
                : bin.ItemCount switch
                {
                    0 => "Empty",
                    1 => $"1 item · {FormatSize(bin.SizeInBytes)}",
                    _ => $"{bin.ItemCount:N0} items · {FormatSize(bin.SizeInBytes)}"
                };
        }

        private void OpenRecycleBin(object sender, RoutedEventArgs e)
        {
            try
            {
                using var explorer = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        "explorer.exe"),
                    Arguments = "shell:RecycleBinFolder",
                    UseShellExecute = true
                });
            }
            catch (Win32Exception)
            {
                AppDialog.Show("Could not open the Recycle Bin.",
                    "Disk Cleaner", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static Border MakeCard(UIElement content)
        {
            var card = new Border
            {
                Child = content,
                Padding = new Thickness(20),
                Background = Brushes.White,
                BorderBrush = Track,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14)
            };
            card.SetResourceReference(StyleProperty, "CardStyle");
            return card;
        }

        private static StackPanel MakeIconRow(string glyph, UIElement content)
        {
            var icon = MakeIcon(glyph, 28, Blue);
            icon.Margin = new Thickness(0, 4, 14, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(icon);
            row.Children.Add(content);
            return row;
        }

        private static Button MakeButton(string label, string style, string? glyph = null)
        {
            var button = new Button { Content = label };
            button.SetResourceReference(StyleProperty, style);
            AutomationProperties.SetName(button, label);

            if (glyph is not null)
            {
                var icon = MakeIcon(glyph, 16, Brushes.White);
                icon.Margin = new Thickness(0, 0, 7, 0);
                button.Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { icon, new TextBlock { Text = label } }
                };
            }

            return button;
        }

        private static TextBlock MakeIcon(string glyph, double size, Brush color)
        {
            var icon = MakeText(glyph, size, color);
            icon.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
             return icon;
        }

        private static TextBlock MakeText(string text, double size, Brush color, bool bold = false)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = color,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
            };
        }

        private static Brush MakeBrush(byte red, byte green, byte blue)
        {
            var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }

        private static string FormatSize(long bytes) => bytes switch
        {
            >= 1_073_741_824 => $"{bytes / 1_073_741_824d:N1} GiB",
            >= 1_048_576 => $"{bytes / 1_048_576d:N1} MiB",
            >= 1_024 => $"{bytes / 1_024d:N1} KiB",
            _ => $"{bytes:N0} B"
        };

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        private struct RecycleBinInfo
        {
            public uint StructureSize;
            public long SizeInBytes;
            public long ItemCount;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHQueryRecycleBinW(
            string? rootPath, ref RecycleBinInfo info);
    }
}