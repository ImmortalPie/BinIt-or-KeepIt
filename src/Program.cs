using System;
using System.Windows;
using System.Windows.Media;

namespace BinItOrKeepIt
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            UiTheme.ApplyGlobalDarkStyles(app.Resources);

            app.DispatcherUnhandledException += (sender, args) =>
            {
                MessageBox.Show(
                    "Something unexpected happened:\n\n" + args.Exception.Message + "\n\nNo photos were moved or deleted.",
                    "BinIt or KeepIt",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                args.Handled = true;
            };

            MainWindow window = new MainWindow();
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
            app.Run(window);
        }
    }
}
