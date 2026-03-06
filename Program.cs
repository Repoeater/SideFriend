using System;
using System.IO;

namespace StageManager;

class Program
{
    [STAThread]
    static void Main()
    {
        try
        {
            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
        catch (Exception ex)
        {
            File.WriteAllText(@"C:\Users\finle\tools\stage-manager\error.txt", ex.ToString());
        }
    }
}
