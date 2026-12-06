using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MessageBox = DiskCleaner.AppDialog;

namespace DiskCleaner
{
    public sealed class SecurityScanPage : UserControl
    {
        private readonly Button quickScanButton = new()
        {
            Content = "Quick scan",
            Margin = new Thickness(0, 0, 8, 6)
        };

        private readonly ProgressBar scanProgress = new()
        {
            Height = 6,
            IsIndeterminate = true,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 12, 0, 0)
        };

        private readonly TextBlock statusText = new()
        {
            Text = "Ready to scan.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };

        public SecurityScanPage()
        {
            var navy = new SolidColorBrush(Color.FromRgb(21, 34, 57));
            var muted = new SolidColorBrush(Color.FromRgb(82, 100, 125));

            Foreground = navy;
            statusText.Foreground = muted;
            scanProgress.SetResourceReference(ForegroundProperty, "AccentBrush");

            quickScanButton.SetResourceReference(StyleProperty, "ActionButtonStyle");
            quickScanButton.Click += QuickScan_Click;

            var openSecurityButton = new Button
            {
                Content = "Open Windows Security",
                Margin = new Thickness(0, 0, 0, 6)
            };
            openSecurityButton.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
            openSecurityButton.Click += OpenWindowsSecurity_Click;

            var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            buttons.Children.Add(quickScanButton);
            buttons.Children.Add(openSecurityButton);

            var cardContent = new StackPanel();
            cardContent.Children.Add(buttons);
            cardContent.Children.Add(statusText);
            cardContent.Children.Add(scanProgress);

            var card = new Border
            {
                Padding = new Thickness(16),
                Child = cardContent
            };
            card.SetResourceReference(StyleProperty, "CardStyle");

            var page = new StackPanel();
            page.Children.Add(new TextBlock
            {
                Text = "Security scan",
                Foreground = navy,
                FontSize = 30,
                FontWeight = FontWeights.SemiBold
            });
            page.Children.Add(new TextBlock
            {
                Text = "Run a Microsoft Defender quick scan and review its findings in Windows Security.",
                Foreground = muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 14)
            });
            page.Children.Add(card);

            Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = page
            };
        }

        private async void QuickScan_Click(object sender, RoutedEventArgs e)
        {
            quickScanButton.IsEnabled = false;
            scanProgress.Visibility = Visibility.Visible;
            statusText.Text = "Starting Microsoft Defender…";

            try
            {
                string powerShell = Path.Combine(Environment.SystemDirectory,
                    "WindowsPowerShell", "v1.0", "powershell.exe");

                var startInfo = new ProcessStartInfo
                {
                    FileName = powerShell,
                    Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -Command "
                              + "\"Start-MpScan -ScanType QuickScan -ErrorAction Stop\"",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException(
                        "Could not start Microsoft Defender.");

                statusText.Text = "Microsoft Defender is running the quick scan…";
                await process.WaitForExitAsync();

                statusText.Text = process.ExitCode == 0
                    ? "Quick scan command completed. Open Windows Security to review the scan and any findings."
                    : "Microsoft Defender could not complete the request. Open Windows Security to check its status.";
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                statusText.Text = "Quick scan cancelled before it started.";
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                statusText.Text = "Could not start Quick scan. Try opening Windows Security.";
            }
            finally
            {
                scanProgress.Visibility = Visibility.Collapsed;
                quickScanButton.IsEnabled = true;
            }
        }

        private void OpenWindowsSecurity_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "windowsdefender:",
                    UseShellExecute = true
                });
            }
            catch (Win32Exception)
            {
                MessageBox.Show(
                    "Open Windows Security from the Windows Start menu.",
                    "Disk Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }
}