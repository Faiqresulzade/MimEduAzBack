using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Domain.Entities;
using MimeduAz.Infrastructure.Ai;
using MimeduAz.Infrastructure.Certificates;
using MimeduAz.Infrastructure.Identity;
using MimeduAz.Infrastructure.Email;
using MimeduAz.Infrastructure.Logging;
using MimeduAz.Infrastructure.Payments;
using MimeduAz.Infrastructure.Persistence;
using MimeduAz.Infrastructure.Storage;

namespace MimeduAz.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string webRootPath)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "\"ConnectionStrings:DefaultConnection\" konfiqurasiyası tapılmadı.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);

                // Supabase-in transaction pooler-i (port 6543) qısa müddətli kəsilmələr verə bilir.
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorCodesToAdd: null);
            }));

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();

        // Sertifikat renderi vəziyyət saxlamır - singleton kifayətdir.
        services.AddSingleton<ICertificateDocumentService, CertificateDocumentService>();

        // Render-in diski hər restart/deploy-da silinir: production-da fayllar Supabase Storage-dədir.
        // Açar verilməyibsə (development) lokal disk istifadə olunur.
        services.Configure<SupabaseStorageOptions>(configuration.GetSection(SupabaseStorageOptions.SectionName));
        var supabase = configuration.GetSection(SupabaseStorageOptions.SectionName).Get<SupabaseStorageOptions>()
            ?? new SupabaseStorageOptions();

        if (supabase.IsConfigured)
        {
            services.AddHttpClient<SupabaseFileStorageService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(supabase.TimeoutSeconds);
                client.DefaultRequestHeaders.Add("apikey", supabase.ServiceKey);
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", supabase.ServiceKey);
            });
            services.AddScoped<IFileStorageService>(sp => sp.GetRequiredService<SupabaseFileStorageService>());
        }
        else
        {
            services.AddScoped<IFileStorageService>(sp => new LocalFileStorageService(
                sp.GetRequiredService<IOptions<FileStorageOptions>>(),
                webRootPath,
                sp.GetRequiredService<ILogger<LocalFileStorageService>>()));
        }

        // KSQ kart oxuma: vaxt limiti oxuyucunun özündədir (OpenRouter:TimeoutSeconds),
        // HttpClient-in öz limiti yalnız ehtiyat üçündür.
        services.AddHttpClient<IKsqCardReader, OpenRouterCardReader>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds + 15);
        });

        // KSQ köməkçi AI sorğuları (açar, həll, meyar, ballama): hər sorğunun öz vaxt limiti var (≤170 s).
        services.AddHttpClient<IKsqAiClient, OpenRouterKsqAiClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(200);
        });

        // AzeriCard: server-server sorğular (tamamlama, status, qaytarma) üçün HttpClient.
        services.AddHttpClient<IPaymentGateway, AzeriCardGateway>();

        // Pending sifarişlərin bankdan statusunu yoxlayan fon işi.
        services.AddHostedService<PaymentStatusWorker>();
        services.AddHostedService<Folders.FolderExpiryWorker>();
        services.AddHostedService<Folders.CabinetExamWorker>();
        services.AddHostedService<Trainings.TrainingReminderWorker>();
        services.AddSingleton<IPosterImageProcessor, Images.PosterImageProcessor>();
        services.AddHostedService<Images.PosterBackfillWorker>();

        // Müəllim qovluqlarının sənədləri: Drive yalnız oxunur, endirilən hər nüsxəyə gizli iz qoyulur.
        services.Configure<GoogleDriveOptions>(configuration.GetSection(GoogleDriveOptions.SectionName));
        services.AddMemoryCache();
        // Singleton: xidmət hesabının tokeni və metadata keşi sorğular arasında paylaşılır.
        services.AddHttpClient(nameof(Folders.GoogleDriveClient), client => client.Timeout = TimeSpan.FromSeconds(90));
        services.AddSingleton<IDriveClient>(sp => ActivatorUtilities.CreateInstance<Folders.GoogleDriveClient>(
            sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(Folders.GoogleDriveClient))));
        services.AddSingleton<IDocumentMarker, Folders.DocumentMarker>();

        services.AddScoped<DataSeeder>();

        // Audit log: növbə singleton-dur, bazaya yazan servis arxa planda işləyir.
        services.AddSingleton<RequestLogQueue>();
        services.AddSingleton<IRequestLogSink>(sp => sp.GetRequiredService<RequestLogQueue>());
        services.AddHostedService<RequestLogWriter>();

        // E-poçt eyni nümunə ilə: sorğu növbəyə yazır, SMTP arxa planda işləyir.
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailQueue>(sp => sp.GetRequiredService<EmailQueue>());
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddHostedService<EmailBackgroundSender>();

        return services;
    }
}
