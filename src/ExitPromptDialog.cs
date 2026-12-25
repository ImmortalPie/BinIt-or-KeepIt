using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BinItOrKeepIt
{
    internal enum ExitPromptChoice
    {
        Cancel,
        ReviewNow,
        SaveAndExit
    }

    internal sealed class ExitPromptDialog : Window
    {
        public ExitPromptChoice Choice { get; private set; }

        public ExitPromptDialog(Window owner, int markedToBinCount, int markedToMoveCount)
        {
            Choice = ExitPromptChoice.Cancel;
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
            card.Effect = UiTheme.CreateCardShadow();

            StackPanel stack = new StackPanel();

            TextBlock title = new TextBlock();
            title.Text = "Before you go";
            title.FontFamily = UiTheme.PrimaryFont;
            title.FontSize = 22;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = UiTheme.TextPrimary;
            title.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(title);

            string summaryMessage;
            if (markedToBinCount > 0 && markedToMoveCount > 0)
            {
                summaryMessage = string.Format(
                    "You have {0} marked to bin and {1} marked to move. Review them before closing?",
                    UiTheme.Plural(markedToBinCount, "photo", "photos"),
                    UiTheme.Plural(markedToMoveCount, "photo", "photos"));
            }
            else if (markedToMoveCount > 0)
            {
                summaryMessage = string.Format(
                    "You have {0} marked to move to chosen folders. Review them before closing?",
                    UiTheme.Plural(markedToMoveCount, "photo", "photos"));
            }
            else
            {
                summaryMessage = string.Format(
                    "You have {0} marked to bin. Review them before closing?",
                    UiTheme.Plural(markedToBinCount, "photo", "photos"));
            }

            TextBlock msg = new TextBlock();
            msg.Text = summaryMessage;
            msg.FontFamily = UiTheme.PrimaryFont;
            msg.FontSize = 16.5;
            msg.Foreground = UiTheme.TextSecondary;
            msg.TextWrapping = TextWrapping.Wrap;
            msg.LineHeight = 24;
            msg.Margin = new Thickness(0, 0, 0, 26);
            stack.Children.Add(msg);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Vertical;

            Button reviewBtn = UiTheme.CreateStyledButton(
                "Review Now",
                UiTheme.CreateReviewIcon(Brushes.White, 19),
                UiTheme.NeutralBlue,
                UiTheme.NeutralBlueHover,
                UiTheme.NeutralBluePressed,
                Brushes.White,
                null,
                17,
                FontWeights.SemiBold,
                12,
                new Thickness(20, 13, 20, 13));
            reviewBtn.Margin = new Thickness(0, 0, 0, 10);
            reviewBtn.Click += (s, e) =>
            {
                Choice = ExitPromptChoice.ReviewNow;
                DialogResult = true;
            };
            buttons.Children.Add(reviewBtn);

            Button saveBtn = UiTheme.CreateStyledButton(
                "Save Progress & Exit",
                null,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                16.5,
                FontWeights.Medium,
                12,
                new Thickness(20, 12, 20, 12));
            saveBtn.Margin = new Thickness(0, 0, 0, 10);
            saveBtn.Click += (s, e) =>
            {
                Choice = ExitPromptChoice.SaveAndExit;
                DialogResult = true;
            };
            buttons.Children.Add(saveBtn);

            Button cancelBtn = UiTheme.CreateStyledButton(
                "Cancel",
                null,
                Brushes.Transparent,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.TextSecondary,
                null,
                16,
                FontWeights.Medium,
                12,
                new Thickness(20, 10, 20, 10));
            cancelBtn.Click += (s, e) =>
            {
                Choice = ExitPromptChoice.Cancel;
                DialogResult = false;
            };
            buttons.Children.Add(cancelBtn);

            stack.Children.Add(buttons);
            card.Child = stack;
            Content = card;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Choice = ExitPromptChoice.Cancel;
                    DialogResult = false;
                }
            };
        }
    }
}
