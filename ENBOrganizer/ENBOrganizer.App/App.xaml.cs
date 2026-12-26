using System;
using System.Windows;

namespace ENBOrganizer.App
{
    public partial class App : Application
    {
        public App() 
        {
            System.IO.Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            var args = Environment.GetCommandLineArgs();
            if (args.Length == 4 && args[1] == "--apply-update") {
                UpdateService.Apply(args);
                Environment.Exit(0);
            }
            UpdateService.Finish(args);
            Preferences.LoadOptions();
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs eventArgs)
        {
            MessageBox.Show(((Exception)eventArgs.ExceptionObject).Message, "Unhandled Error");
        }
    }
}