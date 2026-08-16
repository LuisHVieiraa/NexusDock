using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace NexusDock;

public sealed class NexusUpdateService
{
    private const string UpdateSourceFileName = "update-source.txt";

    public string CurrentVersion =>
        Assembly.GetExecutingAssembly()
            .GetName()
            .Version?
            .ToString(3) ?? "1.1.0";

    public string? GetRepositoryUrl()
    {
        try
        {
            string path = Path.Combine(
                AppContext.BaseDirectory,
                UpdateSourceFileName);

            if (!File.Exists(path))
                return null;

            string value = File.ReadAllText(path).Trim();

            if (string.IsNullOrWhiteSpace(value) ||
                value.Contains("SEU_USUARIO", StringComparison.OrdinalIgnoreCase))
                return null;

            return value;
        }
        catch
        {
            return null;
        }
    }

    private UpdateManager? CreateManager()
    {
        string? repo = GetRepositoryUrl();
        if (string.IsNullOrWhiteSpace(repo))
            return null;

        var source = new GithubSource(
            repo,
            accessToken: null,
            prerelease: false);

        return new UpdateManager(source);
    }

    public async Task<NexusUpdateCheckResult> CheckAsync()
    {
        try
        {
            var mgr = CreateManager();

            if (mgr is null)
            {
                return new NexusUpdateCheckResult
                {
                    State = NexusUpdateState.NotConfigured,
                    CurrentVersion = CurrentVersion,
                    Message = "Fonte de atualização ainda não configurada."
                };
            }

            // dotnet run / portable development builds are not managed installations.
            if (!mgr.IsInstalled)
            {
                return new NexusUpdateCheckResult
                {
                    State = NexusUpdateState.NotInstalled,
                    CurrentVersion = CurrentVersion,
                    Message = "Atualizações automáticas ficam ativas após instalar o NexusDock pelo Setup."
                };
            }

            UpdateInfo? update = await mgr.CheckForUpdatesAsync();

            if (update is null)
            {
                return new NexusUpdateCheckResult
                {
                    State = NexusUpdateState.UpToDate,
                    CurrentVersion = mgr.CurrentVersion?.ToString() ?? CurrentVersion,
                    Message = "Você já está na versão mais recente."
                };
            }

            return new NexusUpdateCheckResult
            {
                State = NexusUpdateState.Available,
                CurrentVersion = mgr.CurrentVersion?.ToString() ?? CurrentVersion,
                AvailableVersion = update.TargetFullRelease.Version?.ToString(),
                Update = update,
                Manager = mgr,
                Message = $"NexusDock {update.TargetFullRelease.Version} disponível."
            };
        }
        catch (Exception ex)
        {
            return new NexusUpdateCheckResult
            {
                State = NexusUpdateState.Error,
                CurrentVersion = CurrentVersion,
                Message = ex.GetBaseException().Message
            };
        }
    }

    public async Task DownloadAsync(
        NexusUpdateCheckResult result,
        Action<int>? progress = null)
    {
        if (result.Manager is null || result.Update is null)
            throw new InvalidOperationException("Nenhuma atualização válida foi selecionada.");

        await result.Manager.DownloadUpdatesAsync(
            result.Update,
            progress);
    }

    public void ApplyAndRestart(NexusUpdateCheckResult result)
    {
        if (result.Manager is null || result.Update is null)
            throw new InvalidOperationException("Nenhuma atualização foi baixada.");

        result.Manager.ApplyUpdatesAndRestart(
            result.Update.TargetFullRelease);
    }
}

public enum NexusUpdateState
{
    NotConfigured,
    NotInstalled,
    UpToDate,
    Available,
    Downloaded,
    Error
}

public sealed class NexusUpdateCheckResult
{
    public NexusUpdateState State { get; set; }
    public string CurrentVersion { get; set; } = "";
    public string? AvailableVersion { get; set; }
    public string Message { get; set; } = "";
    public UpdateInfo? Update { get; set; }
    public UpdateManager? Manager { get; set; }
}
