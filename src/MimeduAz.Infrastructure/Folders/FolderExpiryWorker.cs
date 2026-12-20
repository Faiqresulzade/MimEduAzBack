using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Services;

namespace MimeduAz.Infrastructure.Folders;

/// <summary>Saatda bir dəfə müddəti bitən və bitməyə yaxın qovluq girişləri barədə xəbər verir.</summary>
public sealed class FolderExpiryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<FolderExpiryWorker> _logger;

    public FolderExpiryWorker(IServiceScopeFactory scopes, ILogger<FolderExpiryWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Migration-lar tətbiq olunsun deyə ilk yoxlama bir az gözləyir.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            while (true)
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IFolderService>().ProcessExpirationsAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Qovluq müddətlərinin yoxlanması uğursuz oldu.");
                }

                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Server dayanır.
        }
    }
}
