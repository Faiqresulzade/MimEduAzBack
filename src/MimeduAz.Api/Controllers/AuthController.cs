using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Auth;
using MimeduAz.Contracts.Common;

namespace MimeduAz.Api.Controllers;

/// <summary>Qeydiyyat, giriş və token idarəetməsi.</summary>
[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth) => _auth = auth;

    /// <summary>Yeni müəllim hesabı yaradır. admin@mimedu.az avtomatik Admin rolu alır.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct) =>
        Ok(await _auth.RegisterAsync(request, ct));

    /// <summary>E-poçt və şifrə ilə giriş. Access + refresh token qaytarır.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await _auth.LoginAsync(request, ct));

    /// <summary>Google düyməsi üçün Client ID. Google girişi qurulmayıbsa <c>clientId: null</c>.</summary>
    [HttpGet("google/config")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(GoogleConfigResponse), StatusCodes.Status200OK)]
    public ActionResult<GoogleConfigResponse> GoogleConfig() => Ok(_auth.GetGoogleConfig());

    /// <summary>
    /// Google ID token ilə giriş. Eyni e-poçtlu hesab varsa ona daxil olur (avtomatik birləşmə).
    /// Yeni istifadəçidə <c>accountType</c> yoxdursa <c>requiresAccountType: true</c> qaytarır —
    /// frontend hesab növünü soruşub eyni token ilə təkrar göndərir.
    /// </summary>
    [HttpPost("google")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(GoogleLoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<GoogleLoginResponse>> Google(GoogleLoginRequest request, CancellationToken ct) =>
        Ok(await _auth.GoogleLoginAsync(request, ct));

    /// <summary>Refresh token-i yenisi ilə əvəz edib yeni access token verir (rotasiya).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshTokenRequest request, CancellationToken ct) =>
        Ok(await _auth.RefreshAsync(request, ct));

    /// <summary>Refresh token-i ləğv edir.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request, ct);
        return NoContent();
    }

    /// <summary>Cari istifadəçinin profili.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) =>
        Ok(await _auth.GetCurrentUserAsync(ct));

    /// <summary>Əlaqə nömrəsini saxlayır (təlimə yazılanda istənilir).</summary>
    [HttpPut("me/phone")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UserDto>> UpdatePhone(UpdatePhoneRequest request, CancellationToken ct) =>
        Ok(await _auth.UpdatePhoneAsync(request, ct));

    /// <summary>
    /// Şifrəni dəyişir. Bütün köhnə sessiyalar bağlanır, bu cihaz üçün yeni token cütü qaytarılır.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> ChangePassword(ChangePasswordRequest request, CancellationToken ct) =>
        Ok(await _auth.ChangePasswordAsync(request, ct));

    /// <summary>Unudulmuş şifrə: hesab varsa e-poçta bərpa linki gedir. Cavab hesabın olub-olmadığını bildirmir.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ForgotPasswordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ForgotPasswordResponse>> ForgotPassword(
        ForgotPasswordRequest request, [FromServices] IPasswordResetService reset, CancellationToken ct) =>
        Ok(await reset.RequestAsync(request, ct));

    /// <summary>Bərpa linkindəki kodla yeni şifrə təyin edir. Bütün sessiyalar bağlanır.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request, [FromServices] IPasswordResetService reset, CancellationToken ct)
    {
        await reset.ResetAsync(request, ct);
        return NoContent();
    }

    /// <summary>
    /// Şagird hesabını müəllif hesabına yüksəldir — bundan sonra Resurs Bankına
    /// material yükləyib sata bilər. Artıq müəllifdirsə heç nə dəyişmir.
    /// Yeni rol növbəti token-də əks olunur, ona görə sonra /auth/refresh çağırılmalıdır.
    /// </summary>
    [HttpPost("become-author")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserDto>> BecomeAuthor(BecomeAuthorRequest? request, CancellationToken ct) =>
        Ok(await _auth.BecomeAuthorAsync(request ?? new BecomeAuthorRequest(null), ct));

    /// <summary>
    /// Cari istifadəçinin hesabını həmişəlik silir: şəxsi data silinir, giriş bağlanır.
    /// Sifariş və sertifikat qeydləri adsız saxlanır. Geri qaytarılmır.
    /// </summary>
    [HttpDelete("me")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeleteMe(
        [FromServices] ITeacherVerificationService verifications,
        [FromServices] IExamService exams,
        [FromServices] ICurrentUserService currentUser,
        CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var photos = await exams.GetPhotoPathsOfUserAsync(userId, ct);
        await _auth.DeleteCurrentAccountAsync(ct);
        await exams.DeletePhotoFilesAsync(photos, ct);
        await verifications.RemoveForUserAsync(userId, ct);
        return NoContent();
    }
}
