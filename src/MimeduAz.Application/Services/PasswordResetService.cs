using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Contracts.Auth;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Application.Services;

public interface IPasswordResetService
{
    /// <summary>
    /// Hesab varsa bərpa linkini e-poçta göndərir. Hesabın olub-olmadığını bildirmir;
    /// yalnız saytda e-poçt göndərişinin qurulub-qurulmadığını qaytarır.
    /// </summary>
    Task<ForgotPasswordResponse> RequestAsync(ForgotPasswordRequest request, CancellationToken ct);

    /// <summary>Admin üçün: istifadəçinin birdəfəlik bərpa kodu (24 saat). Admin hesabı üçün verilmir.</summary>
    Task<PasswordResetLinkDto> IssueForUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Kodu yoxlayıb yeni şifrəni yazır, bütün sessiyaları bağlayır.</summary>
    Task ResetAsync(ResetPasswordRequest request, CancellationToken ct);
}

/// <summary>Bir ünvana ardıcıl məktubların və kütləvi göndərişin qarşısını alır (yaddaşda).</summary>
public sealed class PasswordResetThrottle
{
    private static readonly TimeSpan PerAddress = TimeSpan.FromMinutes(3);
    private const int MaxPerHour = 60;

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _sent = new();
    private readonly object _gate = new();
    private readonly TimeProvider _time;

    public PasswordResetThrottle(TimeProvider time) => _time = time;

    public bool TryAcquire(Guid userId)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            foreach (var old in _sent.Where(p => now - p.Value > TimeSpan.FromHours(1)).ToList())
            {
                _sent.TryRemove(old.Key, out _);
            }

            if (_sent.Count >= MaxPerHour || (_sent.TryGetValue(userId, out var last) && now - last < PerAddress))
            {
                return false;
            }

            _sent[userId] = now;
            return true;
        }
    }
}

/// <summary>
/// Şifrə bərpası. Kod bazada saxlanılmır: istifadəçinin hazırkı SecurityStamp və şifrə hash-i ilə imzalanır,
/// ona görə şifrə dəyişən kimi (və ya müddət bitəndə) etibarsız olur — yəni birdəfəlikdir.
/// </summary>
public sealed class PasswordResetService : IPasswordResetService
{
    private static readonly TimeSpan EmailLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan AdminLifetime = TimeSpan.FromHours(24);
    private const string InvalidMessage = "Link etibarsızdır və ya vaxtı bitib. Yeni link istəyin.";

    private readonly IApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly INotificationService _notifications;
    private readonly PasswordResetThrottle _throttle;
    private readonly EmailOptions _email;
    private readonly byte[] _key;
    private readonly TimeProvider _time;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        IApplicationDbContext db,
        UserManager<ApplicationUser> users,
        INotificationService notifications,
        PasswordResetThrottle throttle,
        IOptions<EmailOptions> email,
        IOptions<JwtOptions> jwt,
        TimeProvider time,
        ILogger<PasswordResetService> logger)
    {
        _db = db;
        _users = users;
        _notifications = notifications;
        _throttle = throttle;
        _email = email.Value;
        _time = time;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(jwt.Value.SecretKey))
        {
            throw new InvalidOperationException("Jwt:SecretKey boşdur.");
        }

        // JWT imzası ilə qarışmasın deyə ayrıca törəmə açar.
        _key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwt.Value.SecretKey), "mimedu:password-reset:v1"u8.ToArray());
    }

    public async Task<ForgotPasswordResponse> RequestAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        if (!_email.IsConfigured)
        {
            return new ForgotPasswordResponse(false);
        }

        var user = await _users.FindByEmailAsync(request.Email.Trim());
        if (user is not null && _throttle.TryAcquire(user.Id))
        {
            var (token, _) = CreateToken(user, EmailLifetime);
            _notifications.EmailUser(
                user,
                "Şifrənin bərpası",
                "mimedu.az hesabınız üçün yeni şifrə təyin etmək istəyi gəldi. Aşağıdakı düymə 1 saat işləyir.\n"
                    + "Bunu siz istəməmisinizsə, məktubu nəzərə almayın — şifrəniz dəyişməyib.",
                $"/sifre-berpa#{token}");
        }

        return new ForgotPasswordResponse(true);
    }

    public async Task<PasswordResetLinkDto> IssueForUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString())
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");

        if (await _users.IsInRoleAsync(user, AppRoles.Admin))
        {
            throw new BadRequestException("Admin hesabı üçün bərpa linki yaradılmır.");
        }

        if (user.LockoutEnd == DateTimeOffset.MaxValue)
        {
            throw new BadRequestException("Bu hesab silinib.");
        }

        var (token, expiresAt) = CreateToken(user, AdminLifetime);
        _logger.LogInformation("Admin şifrə bərpa linki yaratdı. UserId: {UserId}", user.Id);
        return new PasswordResetLinkDto(token, expiresAt);
    }

    public async Task ResetAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var parts = request.Token.Split('.');
        if (parts.Length != 3
            || !Guid.TryParseExact(parts[0], "N", out var userId)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
            || expires < _time.GetUtcNow().ToUnixTimeSeconds())
        {
            throw new BadRequestException(InvalidMessage);
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null
            || user.LockoutEnd == DateTimeOffset.MaxValue
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Sign(user, expires)), Encoding.ASCII.GetBytes(parts[2])))
        {
            throw new BadRequestException(InvalidMessage);
        }

        user.PasswordHash = _users.PasswordHasher.HashPassword(user, request.NewPassword);
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        var now = _time.GetUtcNow().UtcDateTime;
        var tokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }

        // Yeni SecurityStamp ilə birlikdə hamısını bir dəfəyə saxlayır.
        var updated = await _users.UpdateSecurityStampAsync(user);
        if (!updated.Succeeded)
        {
            throw new BadRequestException("Şifrə saxlanmadı. Yenidən cəhd edin.");
        }

        _logger.LogInformation("Şifrə bərpa linki ilə dəyişdirildi. UserId: {UserId}", userId);
    }

    private (string Token, DateTime ExpiresAt) CreateToken(ApplicationUser user, TimeSpan lifetime)
    {
        var expiresAt = _time.GetUtcNow().Add(lifetime);
        var unix = expiresAt.ToUnixTimeSeconds();
        return ($"{user.Id:N}.{unix.ToString(CultureInfo.InvariantCulture)}.{Sign(user, unix)}", expiresAt.UtcDateTime);
    }

    private string Sign(ApplicationUser user, long expires) =>
        Convert.ToHexString(HMACSHA256.HashData(
            _key, Encoding.UTF8.GetBytes(FormattableString.Invariant(
                $"{user.Id:N}|{expires}|{user.SecurityStamp}|{user.PasswordHash}")))).ToLowerInvariant();
}
