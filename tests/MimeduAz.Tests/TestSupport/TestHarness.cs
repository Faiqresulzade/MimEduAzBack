using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Services;
using MimeduAz.Domain.Entities;
using MimeduAz.Infrastructure.Persistence;

namespace MimeduAz.Tests.TestSupport;

/// <summary>Testlər üçün InMemory DbContext və sadə saxta (fake) asılılıqlar.</summary>
public static class TestHarness
{
    public static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"mimedu-tests-{Guid.NewGuid()}")
            .EnableSensitiveDataLogging()
            .Options;

        return new ApplicationDbContext(options);
    }

    public static IOptions<CommissionOptions> Commission(decimal percent = 0.30m) =>
        Options.Create(new CommissionOptions { ResourcePercent = percent });

    public static IOptions<FileStorageOptions> FileStorage(long maxBytes = 25 * 1024 * 1024) =>
        Options.Create(new FileStorageOptions
        {
            RootPath = "uploads/resources",
            MaxFileSizeBytes = maxBytes,
            AllowedExtensions = new[] { ".pdf", ".docx", ".pptx" }
        });

    public static NullLogger<T> Logger<T>() => NullLogger<T>.Instance;
}

/// <summary>Kvota yoxlamadan AI çağırışını birbaşa icra edir (kvotanın özü AiQuotaServiceTests-də yoxlanır).</summary>
public sealed class PassThroughAiQuota : IAiQuotaService
{
    public List<MimeduAz.Domain.Enums.AiFeature> Features { get; } = new();

    public Task<T> RunAsync<T>(MimeduAz.Domain.Enums.AiFeature feature, int images, Func<Task<T>> call, CancellationToken ct)
    {
        Features.Add(feature);
        return call();
    }

    public Task<MimeduAz.Contracts.Ai.AiQuotaDto> GetMyQuotaAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task<MimeduAz.Contracts.Ai.AiUsageSummaryDto> GetSummaryAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task<MimeduAz.Contracts.Ai.AiUsageSummaryDto> UpdateLimitsAsync(MimeduAz.Contracts.Ai.UpdateAiLimitsRequest request, CancellationToken ct) =>
        throw new NotSupportedException();
    public Task<MimeduAz.Contracts.Ai.AiQuotaDto> GrantAsync(MimeduAz.Contracts.Ai.GrantAiQuotaRequest request, CancellationToken ct) =>
        throw new NotSupportedException();
}

public sealed class FakeCurrentUserService : ICurrentUserService
{
    public FakeCurrentUserService(Guid? userId = null, bool isAdmin = false, string? email = null)
    {
        UserId = userId;
        IsAdmin = isAdmin;
        Email = email;
    }

    public Guid? UserId { get; set; }
    public string? Email { get; set; }
    public bool IsAuthenticated => UserId is not null;
    public bool IsAdmin { get; set; }

    public Guid RequireUserId() => UserId ?? throw new UnauthorizedException();
}

/// <summary>Faylı diskə yazmadan yadda saxlayan saxta storage.</summary>
/// <summary>Testdə şəkil sıxılmır — orijinal saxlanılır.</summary>
public sealed class NoPosterCompression : IPosterImageProcessor
{
    public Task<MemoryStream?> CompressAsync(Stream source, CancellationToken ct) => Task.FromResult<MemoryStream?>(null);
}

public sealed class FakeFileStorageService : IFileStorageService
{
    private readonly Dictionary<string, byte[]> _files = new();

    public IReadOnlyDictionary<string, byte[]> Files => _files;

    /// <summary>Verilən yollarda faylı olan storage.</summary>
    public FakeFileStorageService With(string path)
    {
        _files[path] = new byte[] { 1 };
        return this;
    }

    public async Task<string> SaveAsync(
        Stream fileStream, string fileName, CancellationToken ct, string? folder = null)
    {
        using var memory = new MemoryStream();
        await fileStream.CopyToAsync(memory, ct);

        var root = string.IsNullOrWhiteSpace(folder) ? "uploads/resources" : folder.Trim('/');
        var path = $"{root}/{Guid.NewGuid()}-{Path.GetFileName(fileName)}";
        _files[path] = memory.ToArray();
        return path;
    }

    public Task<Stream> GetAsync(string filePath, CancellationToken ct) =>
        _files.TryGetValue(filePath, out var bytes)
            ? Task.FromResult<Stream>(new MemoryStream(bytes))
            : throw new FileNotFoundException("Fayl tapılmadı.", filePath);

    public Task DeleteAsync(string filePath, CancellationToken ct)
    {
        _files.Remove(filePath);
        return Task.CompletedTask;
    }

    public string GetPublicUrl(string filePath) => "/" + filePath;
}

/// <summary>
/// Sertifikat renderini əvəz edən saxta servis — unit testlərdə real PNG/PDF
/// yaradılmasına ehtiyac yoxdur, yalnız çağırıldığını yoxlamaq kifayətdir.
/// </summary>
public sealed class FakeCertificateDocumentService : ICertificateDocumentService
{
    public int RenderCount { get; private set; }
    public CertificateDocumentFormat? LastFormat { get; private set; }

    public CertificateDocument Render(
        MimeduAz.Domain.Entities.Certificate certificate, CertificateDocumentFormat format,
        TrainingCertificateDesign? design = null)
    {
        RenderCount++;
        LastFormat = format;

        var isPdf = format == CertificateDocumentFormat.Pdf;
        return new CertificateDocument(
            new byte[] { 1, 2, 3 },
            isPdf ? "application/pdf" : "image/png",
            $"mimedu-sertifikat-{certificate.Code}.{(isPdf ? "pdf" : "png")}");
    }
}

/// <summary>
/// Bildirişləri göndərmək əvəzinə yadda saxlayan saxta servis —
/// testlər SMTP-yə toxunmasın deyə.
/// </summary>
public sealed class FakeNotificationService : INotificationService
{
    private readonly List<Guid> _notified = new();

    public IReadOnlyList<Guid> NotifiedResourceIds => _notified;

    public Task NotifyAdminsOfPendingResourceAsync(Resource resource, CancellationToken ct)
    {
        _notified.Add(resource.Id);
        return Task.CompletedTask;
    }

    public Task NotifyAdminsOfPendingExamAsync(Exam exam, CancellationToken ct)
    {
        _notified.Add(exam.Id);
        return Task.CompletedTask;
    }

    public Task NotifyAdminsOfPendingVerificationAsync(TeacherVerification verification, CancellationToken ct) =>
        Task.CompletedTask;

    public void NotifyTeacherOfVerification(TeacherVerification verification)
    {
    }

    public Task NotifyAdminsAsync(string title, string body, string link, CancellationToken ct) => Task.CompletedTask;

    public void EmailUser(ApplicationUser user, string title, string text, string path)
    {
    }
}
