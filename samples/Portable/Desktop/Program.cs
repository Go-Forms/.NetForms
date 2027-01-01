using System;
using System.Windows.Forms;
using PortableSample;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        DemoFonts.Initialize();
        Application.Run(new MainForm());
    }
}
