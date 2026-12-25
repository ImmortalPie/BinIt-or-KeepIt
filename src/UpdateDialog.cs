using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BinItOrKeepIt
{
    internal sealed class UpdateDialog : Window
    {
        public bool AcceptedDownload { get; private set; }

        private UpdateDialog(Window owner, string titleText, string messageText, bool isUpdatePrompt)
        {
            AcceptedDownload = false;
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;

            Border card = new Border();
            card.Background = UiTheme.SurfaceCard;
            card.BorderBrush = UiTheme.BorderStrong;
            card.BorderThickness = new Thickness(1.5);
            card.CornerRadius = new CornerRadius(16);
            card.Padding = new Thickness(32, 28, 32, 28);
            card.Margin = new Thickness(18);
            card.MaxWidth = 500;
            card.MinWidth = 380;
            card.Effect = UiTheme.CreateCardShadow();

            StackPanel stack = new StackPanel();

            TextBlock title = new TextBlock();
            title.Text = titleText;
            title.FontFamily = UiTheme.PrimaryFont;
            title.FontSize = 22;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = UiTheme.TextPrimary;
            title.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(title);

            TextBlock msg = new TextBlock();
            msg.Text = messageText;
            msg.FontFamily = UiTheme.PrimaryFont;
            msg.FontSize = 16.5;
            msg.Foreground = UiTheme.TextSecondary;
            msg.TextWrapping = TextWrapping.Wrap;
            msg.LineHeight = 24;
            msg.Margin = new Thickness(0, 0, 0, 26);
            stack.Children.Add(msg);

            if (isUpdatePrompt)
            {
                StackPanel buttons = new StackPanel();
                buttons.Orientation = Orientation.Horizontal;
                buttons.HorizontalAlignment = HorizontalAlignment.Right;

                Button laterBtn = UiTheme.CreateStyledButton(
                    "Later",
                    null,
                    UiTheme.SurfaceElevated,
                    UiTheme.SurfaceHover,
                    UiTheme.SurfacePressed,
                    UiTheme.TextPrimary,
                    UiTheme.BorderStrong,
                    16,
                    FontWeights.Medium,
                    11,
                    new Thickness(22, 11, 22, 11));
                laterBtn.Margin = new Thickness(0, 0, 12, 0);
                laterBtn.Click += (s, e) =>
                {
                    AcceptedDownload = false;
                    DialogResult = false;
                };
                buttons.Children.Add(laterBtn);

                Button getBtn = UiTheme.CreateStyledButton(
                    "Get Update",
                    UiTheme.CreateDownloadIcon(Brushes.White, 18),
                    UiTheme.NeutralBlue,
                    UiTheme.NeutralBlueHover,
                    UiTheme.NeutralBluePressed,
                    Brushes.White,
                    null,
                    16.5,
                    FontWeights.SemiBold,
                    11,
                    new Thickness(22, 11, 24, 11));
                getBtn.Click += (s, e) =>
                {
                    AcceptedDownload = true;
                    DialogResult = true;
                };
                buttons.Children.Add(getBtn);

                stack.Children.Add(buttons);
            }
            else
            {
                Button okBtn = UiTheme.CreateStyledButton(
                    "OK",
                    null,
                    UiTheme.NeutralBlue,
                    UiTheme.NeutralBlueHover,
                    UiTheme.NeutralBluePressed,
                    Brushes.White,
                    null,
                    16.5,
                    FontWeights.SemiBold,
                    11,
                    new Thickness(28, 11, 28, 11));
                okBtn.HorizontalAlignment = HorizontalAlignment.Right;
                okBtn.Click += (s, e) =>
                {
                    DialogResult = true;
                };
                stack.Children.Add(okBtn);
            }

            card.Child = stack;
            Content = card;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    AcceptedDownload = false;
                    DialogResult = false;
                }
            };
        }

        public static void ShowUpdateAvailable(Window owner, string latestVersion, string downloadUrl)
        {
            string message = string.Format(
                "A new version of BinIt or KeepIt (v{0}) is available. Would you like to open the download page?",
                latestVersion);

            UpdateDialog dlg = new UpdateDialog(owner, "Update Available", message, true);
            dlg.ShowDialog();

            if (dlg.AcceptedDownload && !string.IsNullOrEmpty(downloadUrl))
            {
                NativeShell.OpenUrl(downloadUrl);
            }
        }

        public static void ShowInfo(Window owner, string title, string message)
        {
            UpdateDialog dlg = new UpdateDialog(owner, title, message, false);
            dlg.ShowDialog();
        }
    }
}
