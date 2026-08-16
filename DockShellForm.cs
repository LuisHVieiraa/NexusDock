using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms.Integration;

namespace NexusDock;

public sealed class DockShellForm : System.Windows.Forms.Form
{
    private NexusTrayService? _trayService;
    private readonly NexusUpdateService _updateService = new();
    private bool _allowExit;

    private readonly ConfigService _configService = new();
    private readonly DockProfilesService _profilesService = new();
    private DockProfilesState _profiles;
    private DockConfig _config;

    private readonly ElementHost _host = new();

    private bool _registered;
    private uint _callbackMessage;
    private System.Windows.Forms.Screen? _screen;

    public DockShellForm()
    {
        _config = _configService.Load();
        _profiles = _profilesService.LoadOrCreate(_config.Items);

        var activeDock = _profiles.Docks.First(x => x.Id == _profiles.ActiveDockId);
        _config.Items = DockProfilesService.CloneItems(activeDock.Items);
        _configService.Save(_config);

        FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = System.Drawing.Color.FromArgb(18, 21, 28);

        _host.Dock = System.Windows.Forms.DockStyle.Fill;
        _host.BackColorTransparent = true;
        _host.Child = new DockView(
            this,
            _configService,
            _profilesService,
            _profiles,
            _config);

        _trayService = new NexusTrayService(this);
        Controls.Add(_host);

        Shown += async (_, _) =>
        {
            SelectScreen();
            RegisterAppBar();
            ApplyVisualEffect();

            // Silent startup check. During development / dotnet run this safely
            // resolves as NotInstalled or NotConfigured.
            await CheckForUpdatesOnStartupAsync();
        };

        FormClosing += (_, _) => UnregisterAppBar();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _callbackMessage = NativeMethods.RegisterWindowMessage("NexusDock_AppBar");
    }

    protected override void WndProc(ref System.Windows.Forms.Message m)
    {
        if (_callbackMessage != 0 && m.Msg == _callbackMessage)
            ApplyDockWidth();

        base.WndProc(ref m);
    }

    private void SelectScreen()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;

        if (_config.MonitorIndex >= 0 && _config.MonitorIndex < screens.Length)
            _screen = screens[_config.MonitorIndex];
        else
            _screen = screens.FirstOrDefault(s => !s.Primary) ?? screens[0];

        _config.MonitorIndex = Array.IndexOf(screens, _screen);
        _configService.Save(_config);
    }

    private NativeMethods.APPBARDATA NewData() => new()
    {
        cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>(),
        hWnd = Handle
    };

    private void RegisterAppBar()
    {
        if (_registered) return;

        var data = NewData();
        data.uCallbackMessage = _callbackMessage;

        NativeMethods.SHAppBarMessage(NativeMethods.ABM_NEW, ref data);
        _registered = true;

        ApplyDockWidth();
    }

    private void UnregisterAppBar()
    {
        if (!_registered) return;

        var data = NewData();
        NativeMethods.SHAppBarMessage(NativeMethods.ABM_REMOVE, ref data);
        _registered = false;
    }

    public void ApplyDockWidth()
    {
        if (!_registered || _screen is null)
            return;

        var b = _screen.Bounds;
        int width = Math.Clamp(_config.Width, 88, 104);

        var data = NewData();
        data.uEdge = NativeMethods.ABE_RIGHT;
        data.rc.left = b.Right - width;
        data.rc.top = b.Top;
        data.rc.right = b.Right;
        data.rc.bottom = b.Bottom;

        NativeMethods.SHAppBarMessage(NativeMethods.ABM_QUERYPOS, ref data);
        data.rc.left = data.rc.right - width;
        NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETPOS, ref data);

        Bounds = new System.Drawing.Rectangle(
            data.rc.left,
            data.rc.top,
            data.rc.right - data.rc.left,
            data.rc.bottom - data.rc.top);
    }

    public void ApplyVisualEffect()
    {
        if (!_config.AcrylicEnabled)
        {
            BackColor = System.Drawing.Color.FromArgb(18, 21, 28);
            return;
        }

        try
        {
            var accent = new NativeMethods.AccentPolicy
            {
                AccentState = NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 2,
                GradientColor = unchecked((int)0x88171A20),
                AnimationId = 0
            };

            int size = Marshal.SizeOf<NativeMethods.AccentPolicy>();
            IntPtr ptr = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(accent, ptr, false);

                var data = new NativeMethods.WindowCompositionAttributeData
                {
                    Attribute = NativeMethods.WindowCompositionAttribute.WCA_ACCENT_POLICY,
                    Data = ptr,
                    SizeOfData = size
                };

                NativeMethods.SetWindowCompositionAttribute(Handle, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        catch { }
    }

    private async System.Threading.Tasks.Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            var result = await _updateService.CheckAsync();

            if (result.State != NexusUpdateState.Available)
                return;

            _trayService?.ShowUpdateAvailable(
                result.AvailableVersion ?? "nova versão");
        }
        catch
        {
            // Update check must never prevent NexusDock from opening.
        }
    }

    public void ShowDockFromTray()
    {
        if (!Visible)
            Show();

        WindowState = System.Windows.Forms.FormWindowState.Normal;
        ShowInTaskbar = false;
        Activate();
        BringToFront();
    }

    public void OpenSettingsFromTray()
    {
        ShowDockFromTray();

        if (_host.Child is DockView dock)
        {
            var window = new SettingsWindow(dock);
            window.Show();
            window.Activate();
        }
    }

    public void HideDockToTray()
    {
        Hide();
    }

    public void ExitNexus()
    {
        _allowExit = true;
        _trayService?.Dispose();
        _trayService = null;
        Close();
        System.Windows.Forms.Application.Exit();
    }

    protected override void OnFormClosing(System.Windows.Forms.FormClosingEventArgs e)
    {
        if (!_allowExit &&
            e.CloseReason == System.Windows.Forms.CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideDockToTray();
            return;
        }

        _trayService?.Dispose();
        _trayService = null;

        base.OnFormClosing(e);
    }

}
