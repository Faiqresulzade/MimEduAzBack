using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Auth;

/// <summary>
/// Qeydiyyat. <paramref name="AccountType"/> göndərilməsə <see cref="Domain.Enums.AccountType.Student"/>
/// qəbul edilir — yəni default hesab təlim alan istifadəçidir.
/// </summary>
public sealed record RegisterRequest(
    string FullName,
    string Email,
    string Password,
    string? Subject,
    AccountType? AccountType = null,
    /// <summary>İstifadə şərtləri və məxfilik siyasəti ilə razılıq - qeydiyyat üçün məcburidir.</summary>
    bool AcceptTerms = false,
    /// <summary>Müəllimin əlaqə nömrəsi. Saytda məcburidir; köhnə mobil versiya göndərmir, ona görə burada null ola bilər.</summary>
    string? Phone = null);

public sealed record LoginRequest(string Email, string Password);

/// <summary>Daxil olmuş istifadəçinin şifrəsini dəyişməsi.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ForgotPasswordRequest(string Email);

/// <summary>EmailAvailable false — saytda e-poçt göndərişi qurulmayıb, istifadəçi dəstəyə yazmalıdır.</summary>
public sealed record ForgotPasswordResponse(bool EmailAvailable);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

/// <summary>Adminin istifadəçiyə göndərəcəyi birdəfəlik kod: <c>{sayt}/sifre-berpa#{ResetToken}</c>.</summary>
public sealed record PasswordResetLinkDto(string ResetToken, DateTime ExpiresAt);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

/// <summary>Şagird hesabını müəllif (Teacher) hesabına yüksəltmək üçün.</summary>
public sealed record BecomeAuthorRequest(string? Subject);

/// <summary>Giriş/qeydiyyat cavabı.</summary>
public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAt,
    UserDto User);

public sealed record UserDto(
    Guid Id,
    string FullName,
    string Email,
    string? Subject,
    IReadOnlyList<string> Roles,
    /// <summary>Resurs yükləyib sata bilirmi (Teacher və ya Admin).</summary>
    bool CanPublishResources,
    DateTime CreatedAt,
    /// <summary>Əlaqə nömrəsi (+994...). Təlimə yazılanda istənilir; null — verilməyib.</summary>
    string? PhoneNumber,
    /// <summary>Məktəb şagirdi hesabı: təlim, qovluq və fayl materialları bağlıdır.</summary>
    bool IsPupil = false);

public sealed class UpdatePhoneRequest
{
    public string Phone { get; set; } = string.Empty;
}

/// <summary>
/// Google ilə giriş. <paramref name="IdToken"/> — Google Identity Services-in verdiyi "credential".
/// Yeni istifadəçi üçün ilk sorğu <paramref name="AccountType"/>-siz gəlir; cavabda
/// <see cref="GoogleLoginResponse.RequiresAccountType"/> true olarsa eyni token hesab növü ilə yenidən göndərilir.
/// </summary>
public sealed record GoogleLoginRequest(string IdToken, AccountType? AccountType = null, bool AcceptTerms = false,
    /// <summary>Yeni müəllimin əlaqə nömrəsi (hesab növü ekranından).</summary>
    string? Phone = null);

/// <summary>
/// Hesab varsa <see cref="Auth"/> doludur. Yoxdursa hesab hələ yaradılmır —
/// <see cref="RequiresAccountType"/> true, frontend "Müəlliməm / Şagirdəm" soruşur.
/// </summary>
public sealed record GoogleLoginResponse(
    bool RequiresAccountType,
    AuthResponse? Auth,
    string? Email,
    string? FullName);

/// <summary>Frontend Google düyməsini yalnız ClientId doludursa göstərir.</summary>
public sealed record GoogleConfigResponse(string? ClientId);
