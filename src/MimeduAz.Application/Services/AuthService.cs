using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Auth;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public sealed class AuthService : IAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IApplicationDbContext _db;
    private readonly IJwtTokenGenerator _tokens;
    private const string GoogleProvider = "Google";

    private readonly ICurrentUserService _currentUser;
    private readonly IGoogleTokenValidator _google;
    private readonly JwtOptions _jwt;
    private readonly GoogleAuthOptions _googleOptions;
    private readonly PaymentOptions _payment;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        IApplicationDbContext db,
        IJwtTokenGenerator tokens,
        ICurrentUserService currentUser,
        IGoogleTokenValidator google,
        IOptions<JwtOptions> jwt,
        IOptions<GoogleAuthOptions> googleOptions,
        IOptions<PaymentOptions> payment,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _db = db;
        _tokens = tokens;
        _currentUser = currentUser;
        _google = google;
        _jwt = jwt.Value;
        _googleOptions = googleOptions.Value;
        _payment = payment.Value;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("Bu e-poçt ünvanı ilə artıq hesab mövcuddur.");
        }

        var phone = TeacherPhone(request.AccountType, request.Phone);

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
            Subject = string.IsNullOrWhiteSpace(request.Subject) ? null : request.Subject.Trim(),
            PhoneNumber = phone,
            CreatedAt = DateTime.UtcNow,
            TermsAcceptedAt = DateTime.UtcNow,
            TermsVersion = _payment.TermsVersion
        };

        var created = await _userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            throw new ValidationFailedException(ToErrorDictionary(created));
        }

        // admin@mimedu.az avtomatik Admin rolu alır (prototipdəki davranış).
        // Qalan hallarda hesab növü seçilir; göndərilməsə şagird sayılır -
        // yəni default istifadəçi təlim alan, material satmayan hesabdır.
        var role = IsAdminEmail(email)
            ? AppRoles.Admin
            : request.AccountType == AccountType.Teacher
                ? AppRoles.Teacher
                : AppRoles.Student;
        await _userManager.AddToRoleAsync(user, role);
        if (role == AppRoles.Student) await _userManager.AddToRoleAsync(user, AppRoles.Pupil);

        _logger.LogInformation("Yeni istifadəçi qeydiyyatdan keçdi. UserId: {UserId}, Rol: {Role}", user.Id, role);

        return await BuildAuthResponseAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await _userManager.FindByEmailAsync(request.Email.Trim());

        // Google ilə açılmış hesabın şifrəsi yoxdur. Qeydiyyat onsuz da e-poçtun mövcudluğunu
        // bildirdiyi üçün bu mesaj əlavə məlumat sızdırmır, amma istifadəçini düz yola yönəldir.
        if (user is not null && !await _userManager.HasPasswordAsync(user))
        {
            throw new UnauthorizedException("Bu hesab Google ilə açılıb — \"Google ilə daxil ol\" düyməsindən istifadə edin.");
        }

        if (user is null || !await _userManager.CheckPasswordAsync(user, request.Password))
        {
            // Hansının səhv olduğunu bildirmirik - hesabların sadalanmasının qarşısını alır.
            throw new UnauthorizedException("E-poçt və ya şifrə yanlışdır.");
        }

        // admin@mimedu.az əvvəlcədən yaradılıbsa belə Admin rolunun olmasını təmin edirik.
        if (IsAdminEmail(user.Email) && !await _userManager.IsInRoleAsync(user, AppRoles.Admin))
        {
            await _userManager.AddToRoleAsync(user, AppRoles.Admin);
        }

        return await BuildAuthResponseAsync(user, ct);
    }

    public GoogleConfigResponse GetGoogleConfig() =>
        new(_googleOptions.IsConfigured ? _googleOptions.ClientId : null);

    public async Task<GoogleLoginResponse> GoogleLoginAsync(GoogleLoginRequest request, CancellationToken ct)
    {
        if (!_googleOptions.IsConfigured)
        {
            throw ExternalServiceException.Unavailable("Google ilə giriş hələ qurulmayıb.");
        }

        var identity = await _google.ValidateAsync(request.IdToken, ct)
                       ?? throw new UnauthorizedException("Google girişi təsdiqlənmədi. Yenidən cəhd edin.");

        if (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
        {
            throw new UnauthorizedException("Google hesabınızın e-poçtu təsdiqlənməyib.");
        }

        // Əvvəl Google bağlantısı ilə, sonra e-poçtla axtarılır: Google e-poçtu təsdiqlədiyi
        // üçün şifrə ilə açılmış köhnə hesab avtomatik birləşir.
        var user = await _userManager.FindByLoginAsync(GoogleProvider, identity.Subject)
                   ?? await _userManager.FindByEmailAsync(identity.Email);

        if (user is not null)
        {
            await LinkGoogleAsync(user, identity);

            if (IsAdminEmail(user.Email) && !await _userManager.IsInRoleAsync(user, AppRoles.Admin))
            {
                await _userManager.AddToRoleAsync(user, AppRoles.Admin);
            }

            return new GoogleLoginResponse(false, await BuildAuthResponseAsync(user, ct), user.Email, user.FullName);
        }

        // Yeni istifadəçi: hesab növü seçilməyibsə hələ heç nə yaradılmır.
        var fullName = string.IsNullOrWhiteSpace(identity.Name)
            ? identity.Email.Split('@')[0]
            : identity.Name.Trim();

        if (request.AccountType is null && !IsAdminEmail(identity.Email))
        {
            return new GoogleLoginResponse(true, null, identity.Email, fullName);
        }

        // Yeni hesab yalnız şərtlərlə razılıqdan sonra yaradılır (hesab növü ekranındakı checkbox).
        if (!request.AcceptTerms)
        {
            throw new ValidationFailedException(
                "acceptTerms", "Qeydiyyat üçün İstifadə şərtləri və Məxfilik siyasəti ilə razılaşmalısınız.");
        }

        user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = identity.Email,
            Email = identity.Email,
            EmailConfirmed = true,
            FullName = fullName,
            PhoneNumber = TeacherPhone(request.AccountType, request.Phone),
            CreatedAt = DateTime.UtcNow,
            TermsAcceptedAt = DateTime.UtcNow,
            TermsVersion = _payment.TermsVersion
        };

        // Şifrəsiz yaradılır - giriş yalnız Google ilə.
        var created = await _userManager.CreateAsync(user);
        if (!created.Succeeded)
        {
            throw new ValidationFailedException(ToErrorDictionary(created));
        }

        var role = IsAdminEmail(identity.Email)
            ? AppRoles.Admin
            : request.AccountType == AccountType.Teacher ? AppRoles.Teacher : AppRoles.Student;
        await _userManager.AddToRoleAsync(user, role);
        if (role == AppRoles.Student) await _userManager.AddToRoleAsync(user, AppRoles.Pupil);
        await LinkGoogleAsync(user, identity);

        _logger.LogInformation("Google ilə yeni istifadəçi. UserId: {UserId}, Rol: {Role}", user.Id, role);

        return new GoogleLoginResponse(false, await BuildAuthResponseAsync(user, ct), user.Email, user.FullName);
    }

    /// <summary>Nömrə yalnız müəllimdən saxlanılır. Yazılıbsa düzgün olmalıdır; göndərilməyibsə (köhnə tətbiq) null.</summary>
    private static string? TeacherPhone(AccountType? accountType, string? value)
    {
        if (accountType != AccountType.Teacher || string.IsNullOrWhiteSpace(value)) return null;
        return PhoneNumbers.Normalize(value)
            ?? throw new ValidationFailedException("phone", "Nömrə düzgün deyil. Məsələn: 050 123 45 67.");
    }

    /// <summary>Google hesabını istifadəçiyə bağlayır (user_logins) və e-poçtu təsdiqlənmiş sayır.</summary>
    private async Task LinkGoogleAsync(ApplicationUser user, GoogleIdentity identity)
    {
        var logins = await _userManager.GetLoginsAsync(user);
        if (!logins.Any(l => l.LoginProvider == GoogleProvider))
        {
            await _userManager.AddLoginAsync(user, new UserLoginInfo(GoogleProvider, identity.Subject, GoogleProvider));
        }

        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await _userManager.UpdateAsync(user);
        }
    }

    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken ct)
    {
        var stored = await _db.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.Token == request.RefreshToken, ct);

        if (stored is null || !stored.IsActive)
        {
            throw new UnauthorizedException("Refresh token etibarsızdır və ya vaxtı bitib.");
        }

        var user = stored.User ?? throw new UnauthorizedException("Refresh token etibarsızdır.");

        // Rotasiya: köhnə token ləğv olunur, yerinə yenisi verilir.
        var newTokenValue = _tokens.CreateRefreshTokenValue();
        stored.RevokedAt = DateTime.UtcNow;
        stored.ReplacedByToken = newTokenValue;

        var replacement = new RefreshToken
        {
            UserId = user.Id,
            Token = newTokenValue,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwt.RefreshTokenExpiryDays)
        };
        _db.RefreshTokens.Add(replacement);
        await _db.SaveChangesAsync(ct);

        var roles = await _userManager.GetRolesAsync(user);
        var access = _tokens.CreateAccessToken(user, roles);

        return new AuthResponse(access.Value, newTokenValue, access.ExpiresAt, ToDto(user, roles));
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct)
    {
        var stored = await _db.RefreshTokens
            .FirstOrDefaultAsync(t => t.Token == request.RefreshToken, ct);

        if (stored is null || !stored.IsActive)
        {
            // Artıq etibarsızdırsa nəticə eynidir - idempotent davranış.
            return;
        }

        stored.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<UserDto> GetCurrentUserAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");

        var roles = await _userManager.GetRolesAsync(user);
        return ToDto(user, roles);
    }

    public async Task<UserDto> UpdatePhoneAsync(UpdatePhoneRequest request, CancellationToken ct)
    {
        var phone = PhoneNumbers.Normalize(request.Phone)
            ?? throw new ValidationFailedException("phone", "Nömrə düzgün deyil. Məsələn: 050 123 45 67.");

        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");

        user.PhoneNumber = phone;
        user.PhoneNumberConfirmed = false;
        await _db.SaveChangesAsync(ct);

        return ToDto(user, await _userManager.GetRolesAsync(user));
    }

    public async Task<AuthResponse> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");

        if (!await _userManager.HasPasswordAsync(user))
        {
            throw new BadRequestException("Bu hesab Google ilə açılıb, saytda şifrəsi yoxdur. Google ilə daxil olmağa davam edin.");
        }

        // Açıq qalmış sessiyadan şifrənin təxmin edilməsinin qarşısı: 5 səhv cəhddən sonra 5 dəqiqə
        // gözləmə (Identity defoltu). Girişə təsir etmir - LoginAsync bu kilidi yoxlamır.
        if (await _userManager.IsLockedOutAsync(user))
        {
            throw new TooManyRequestsException("Çox sayda səhv cəhd oldu. Bir neçə dəqiqə sonra yenidən yoxlayın.");
        }

        // 401 yox, 400: 401 saytda token yenilənməsini işə salır və sorğu təkrarlanır.
        if (!await _userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            await _userManager.AccessFailedAsync(user);
            throw new ValidationFailedException("currentPassword", "Hazırkı şifrə yanlışdır.");
        }

        var changed = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!changed.Succeeded)
        {
            throw new ValidationFailedException(ToErrorDictionary(changed));
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        // Digər cihazlardakı sessiyalar bağlanır; onların access token-i öz qısa müddəti bitəndə sönür.
        var now = DateTime.UtcNow;
        var tokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }

        // Ləğv və yeni token eyni SaveChanges-də yazılır.
        var response = await BuildAuthResponseAsync(user, ct);
        _logger.LogInformation("İstifadəçi şifrəsini dəyişdi. UserId: {UserId}", user.Id);
        return response;
    }

    public async Task DeleteCurrentAccountAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");

        if (await _userManager.IsInRoleAsync(user, AppRoles.Admin))
        {
            throw new BadRequestException("Admin hesabı tətbiqdən silinə bilməz.");
        }

        // Google və digər xarici giriş bağlantıları.
        foreach (var login in await _userManager.GetLoginsAsync(user))
        {
            await _userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
        }

        if (await _userManager.HasPasswordAsync(user))
        {
            await _userManager.RemovePasswordAsync(user);
        }

        var now = DateTime.UtcNow;
        var tokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }

        var carts = await _db.Carts.Where(c => c.UserId == userId).ToListAsync(ct);
        _db.Carts.RemoveRange(carts);
        _db.UserNotifications.RemoveRange(await _db.UserNotifications.Where(n => n.UserId == userId).ToListAsync(ct));

        _db.FolderMemberships.RemoveRange(await _db.FolderMemberships.Where(m => m.UserId == userId).ToListAsync(ct));

        _db.ExamAnswerPhotos.RemoveRange(await _db.ExamAnswerPhotos.Where(p => p.Attempt!.UserId == userId).ToListAsync(ct));

        // Şagirdlərinin nəticəsini başqa heç kim görmür — sahibsiz uşaq məlumatı qalmasın.
        _db.ExamClasses.RemoveRange(await _db.ExamClasses.Where(c => c.OwnerId == userId).ToListAsync(ct));

        var shipped = await _db.Orders
            .Where(o => o.UserId == userId && o.ShippingName != null
                        && (o.Status != OrderStatus.Paid || o.ShippedAt != null))
            .ToListAsync(ct);
        foreach (var order in shipped) order.ClearShippingPersonalData();

        // Şəxsi məlumatlar silinir; Id qalır ki, sifariş, sertifikat və müəllif resursları
        // (onları almış istifadəçilər üçün) pozulmasın.
        var anonymous = $"deleted-{user.Id:N}@deleted.mimedu.az";
        user.FullName = "Silinmiş istifadəçi";
        user.Subject = null;
        user.Email = anonymous;
        user.NormalizedEmail = anonymous.ToUpperInvariant();
        user.UserName = anonymous;
        user.NormalizedUserName = anonymous.ToUpperInvariant();
        user.EmailConfirmed = false;
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.SecurityStamp = Guid.NewGuid().ToString();

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("İstifadəçi hesabını sildi. UserId: {UserId}", user.Id);
    }

    public async Task<UserDto> BecomeAuthorAsync(BecomeAuthorRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");

        // Şagird özünü müəllim edə bilməz — hesab növünü yalnız admin dəyişir.
        if (IsPupil(await _userManager.GetRolesAsync(user)))
        {
            throw new ForbiddenException(
                "Bu, şagird hesabıdır. Müəllimsinizsə, bizə yazın — hesabınızı müəllim hesabına çevirək.");
        }

        if (!string.IsNullOrWhiteSpace(request.Subject))
        {
            user.Subject = request.Subject.Trim();
            await _db.SaveChangesAsync(ct);
        }

        if (!await _userManager.IsInRoleAsync(user, AppRoles.Teacher))
        {
            var added = await _userManager.AddToRoleAsync(user, AppRoles.Teacher);
            if (!added.Succeeded)
            {
                throw new BadRequestException("Müəllif rolu təyin edilə bilmədi.");
            }

            _logger.LogInformation("İstifadəçi müəllif oldu. UserId: {UserId}", user.Id);
        }

        var roles = await _userManager.GetRolesAsync(user);
        return ToDto(user, roles);
    }

    public async Task SetAccountTypeAsync(Guid userId, AccountType accountType, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("İstifadəçi tapılmadı.");
        var roles = await _userManager.GetRolesAsync(user);

        if (roles.Contains(AppRoles.Admin))
        {
            throw new BadRequestException("Admin hesabının növü dəyişdirilmir.");
        }

        var toTeacher = accountType == AccountType.Teacher;
        var target = toTeacher ? new[] { AppRoles.Teacher } : new[] { AppRoles.Student, AppRoles.Pupil };
        var drop = toTeacher ? new[] { AppRoles.Student, AppRoles.Pupil } : new[] { AppRoles.Teacher };
        var add = target.Except(roles).ToList();
        var remove = drop.Intersect(roles).ToList();
        if (add.Count == 0 && remove.Count == 0) return;

        // Əvvəl əlavə, sonra silmə — yarımçıq qalsa belə hesab rolsuz qalmasın.
        var result = add.Count > 0 ? await _userManager.AddToRolesAsync(user, add) : IdentityResult.Success;
        if (result.Succeeded && remove.Count > 0) result = await _userManager.RemoveFromRolesAsync(user, remove);
        if (!result.Succeeded) throw new BadRequestException("Hesab növü dəyişdirilmədi.");

        _db.AddNotification(
            user.Id, NotificationKinds.Message,
            toTeacher ? "Hesabınız müəllim hesabına çevrildi" : "Hesabınız şagird hesabına çevrildi",
            "Dəyişikliyin tam işləməsi üçün hesabdan çıxıb yenidən daxil olun.",
            null);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Hesab növü dəyişdi. UserId: {UserId}, Yeni: {Type}, Admin: {AdminId}", user.Id, accountType, _currentUser.UserId);
    }

    private static bool IsPupil(ICollection<string> roles) =>
        roles.Contains(AppRoles.Pupil) && !roles.Contains(AppRoles.Teacher) && !roles.Contains(AppRoles.Admin);

    private async Task<AuthResponse> BuildAuthResponseAsync(ApplicationUser user, CancellationToken ct)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var access = _tokens.CreateAccessToken(user, roles);

        var refresh = new RefreshToken
        {
            UserId = user.Id,
            Token = _tokens.CreateRefreshTokenValue(),
            ExpiresAt = DateTime.UtcNow.AddDays(_jwt.RefreshTokenExpiryDays)
        };

        _db.RefreshTokens.Add(refresh);
        await _db.SaveChangesAsync(ct);

        return new AuthResponse(access.Value, refresh.Token, access.ExpiresAt, ToDto(user, roles));
    }

    private static bool IsAdminEmail(string? email) =>
        string.Equals(email?.Trim(), AppDefaults.AdminEmail, StringComparison.OrdinalIgnoreCase);

    private static UserDto ToDto(ApplicationUser user, IList<string> roles) => new(
        user.Id,
        user.FullName,
        user.Email ?? string.Empty,
        user.Subject,
        roles.Where(r => r != AppRoles.Pupil).ToList(),
        roles.Any(r => r is AppRoles.Teacher or AppRoles.Admin),
        user.CreatedAt,
        user.PhoneNumber,
        IsPupil(roles));

    private static Dictionary<string, string[]> ToErrorDictionary(IdentityResult result) =>
        result.Errors
            .GroupBy(e => e.Code.Contains("Password", StringComparison.OrdinalIgnoreCase) ? "password" : "email")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
}
