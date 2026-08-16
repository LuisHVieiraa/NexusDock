using System;
using Velopack;

namespace NexusDock;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Must run before WinForms/WPF initialization so Velopack can process
        // install/update/uninstall hooks without loading the full UI.
        VelopackApp.Build()
            .SetArgs(args)
            .Run();

        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
        System.Windows.Forms.Application.Run(new DockShellForm());
    }
}
