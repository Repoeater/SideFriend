using System;
using System.IO;
using System.Windows;

namespace StageManager;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            File.WriteAllText(@"C:\Users\finle\tools\stage-manager\error.txt", ex.ToString());
        }
    }

    private void Application_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        File.AppendAllText(@"C:\Users\finle\tools\stage-manager\error.txt", e.Exception.ToString() + "\n\n");
        e.Handled = true;
        Shutdown();
    }
}
