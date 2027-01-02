using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Services;

namespace MimeduAz.Infrastructure.Folders;

/// <summary>15 dəqiqədən bir Drive-dakı yeni sınaqları kabinet dərslərinə bağlayır.</summary>
public sealed class CabinetExamWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CabinetExamWorker> _logger;

    public CabinetExamWorker(IServiceScopeFactory scopes, ILogger<CabinetExamWorker> logger)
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
                    await scope.ServiceProvider.GetRequiredService<ICabinetExamImporter>().ImportAsync(force: false, stoppingToken);
                }
                catch (BadRequestException ex)
                {
                    // Qovluq hələ paylaşılmayıb və ya Drive qurulmayıb — gözləyirik.
                    _logger.LogInformation("Kabinet sınaqları yoxlanmadı: {Reason}", ex.Message);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Kabinet sınaqlarının Drive-dan yoxlanması uğursuz oldu.");
                }

                await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Server dayanır.
        }
    }
}
