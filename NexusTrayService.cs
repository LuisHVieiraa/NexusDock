using System;
using System.Drawing;
using System.Windows.Forms;

namespace NexusDock;

public sealed class NexusTrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly DockShellForm _shell;

    public NexusTrayService(DockShellForm shell)
    {
        _shell = shell;

        var menu = new ContextMenuStrip();

        var show = new ToolStripMenuItem("Mostrar NEXUS");
        show.Click += (_, _) => _shell.ShowDockFromTray();

        var settings = new ToolStripMenuItem("Configurações");
        settings.Click += (_, _) => _shell.OpenSettingsFromTray();

        var exit = new ToolStripMenuItem("Fechar NEXUS");
        exit.Click += (_, _) => _shell.ExitNexus();

        menu.Items.Add(show);
        menu.Items.Add(settings);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);

        _icon = new NotifyIcon
        {
            Text = "NEXUS",
            Visible = true,
            ContextMenuStrip = menu,
            Icon = ResolveIcon()
        };

        _icon.DoubleClick += (_, _) => _shell.ShowDockFromTray();
    }

    private static Icon ResolveIcon()
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            if (!string.IsNullOrWhiteSpace(exe))
            {
                var extracted = Icon.ExtractAssociatedIcon(exe);
                if (extracted is not null)
                    return extracted;
            }
        }
        catch { }

        return SystemIcons.Application;
    }

    public void ShowUpdateAvailable(string version)
    {
        try
        {
            _icon.BalloonTipTitle = "Atualização do NexusDock";
            _icon.BalloonTipText =
                $"A versão {version} está disponível. Abra Configurações > Atualizações.";
            _icon.BalloonTipIcon = ToolTipIcon.Info;
            _icon.ShowBalloonTip(5000);
        }
        catch { }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
