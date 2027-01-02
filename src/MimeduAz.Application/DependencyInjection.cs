using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Services;

namespace MimeduAz.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<CommissionOptions>(configuration.GetSection(CommissionOptions.SectionName));
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));
        services.Configure<RequestLogOptions>(configuration.GetSection(RequestLogOptions.SectionName));
        services.Configure<CertificateOptions>(configuration.GetSection(CertificateOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<KsqOptions>(configuration.GetSection(KsqOptions.SectionName));
        services.Configure<AiLimitsOptions>(configuration.GetSection(AiLimitsOptions.SectionName));
        services.Configure<GoogleAuthOptions>(configuration.GetSection(GoogleAuthOptions.SectionName));
        services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.SectionName));
        services.Configure<AzeriCardOptions>(configuration.GetSection(AzeriCardOptions.SectionName));
        services.Configure<SellerOptions>(configuration.GetSection(SellerOptions.SectionName));
        services.Configure<OpenRouterOptions>(configuration.GetSection(OpenRouterOptions.SectionName));

        // Hostinq panellərində açar çox vaxt sadə OPENROUTER_API_KEY adı ilə verilir.
        services.PostConfigure<OpenRouterOptions>(options =>
        {
            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                options.ApiKey = configuration["OPENROUTER_API_KEY"];
            }
        });

        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IResourceService, ResourceService>();
        services.AddScoped<ITrainingService, TrainingService>();
        services.AddScoped<ITrainingReminderService, TrainingReminderService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IQuizService, QuizService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<ICabinetService, CabinetService>();
        services.AddScoped<ICabinetExamImporter, CabinetExamImporter>();
        services.AddScoped<ICertificateService, CertificateService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IBlogService, BlogService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IKsqService, KsqService>();
        services.AddScoped<IKsqAiService, KsqAiService>();
        services.AddScoped<IAiUsageTracker, AiUsageTracker>();
        services.AddScoped<IAiQuotaService, AiQuotaService>();
        services.AddScoped<ITrainingSyllabusAiService, TrainingSyllabusAiService>();
        services.AddScoped<OrderFulfillment>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IPayoutService, PayoutService>();
        services.AddScoped<IBookService, BookService>();
        services.AddScoped<IFolderService, FolderService>();
        services.AddScoped<IFolderLibraryService, FolderLibraryService>();
        services.AddSingleton<PreparedFiles>();
        services.AddScoped<IUserNotificationService, UserNotificationService>();
        services.AddScoped<IExamRightsService, ExamRightsService>();
        services.AddScoped<ITeacherVerificationService, TeacherVerificationService>();

        // Limit sayğacları bütün sorğular arasında paylaşılır.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<PasswordResetThrottle>();
        services.AddSingleton<IKsqScanRateLimiter, KsqScanRateLimiter>();

        return services;
    }
}
