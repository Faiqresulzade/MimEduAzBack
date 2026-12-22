using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Services;

namespace MimeduAz.Infrastructure.Trainings;

/// <summary>Saatda bir dəfə vaxtı bitmiş təlimləri və köhnə tarixli posterləri yoxlayır.</summary>
public sealed class TrainingReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<TrainingReminderWorker> _logger;

    public TrainingReminderWorker(IServiceScopeFactory scopes, ILogger<TrainingReminderWorker> logger)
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
                    await scope.ServiceProvider.GetRequiredService<ITrainingReminderService>().RemindAdminsAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Təlim xatırlatmalarının yoxlanması uğursuz oldu.");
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
