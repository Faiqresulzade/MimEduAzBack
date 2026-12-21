using FluentValidation;
using MimeduAz.Contracts.Auth;

namespace MimeduAz.Application.Validators;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Ad və soyad boş ola bilməz.")
            .MaximumLength(150).WithMessage("Ad və soyad 150 simvoldan uzun ola bilməz.");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("E-poçt boş ola bilməz.")
            .EmailAddress().WithMessage("E-poçt ünvanı düzgün deyil.")
            .MaximumLength(256);

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Şifrə boş ola bilməz.")
            .MinimumLength(8).WithMessage("Şifrə ən azı 8 simvol olmalıdır.")
            .Matches("[A-Za-z]").WithMessage("Şifrədə ən azı bir hərf olmalıdır.")
            .Matches("[0-9]").WithMessage("Şifrədə ən azı bir rəqəm olmalıdır.");

        RuleFor(x => x.Subject)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Subject));

        RuleFor(x => x.AcceptTerms)
            .Equal(true).WithMessage("Qeydiyyat üçün İstifadə şərtləri və Məxfilik siyasəti ilə razılaşmalısınız.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("E-poçt boş ola bilməz.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Şifrə boş ola bilməz.");
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("Hazırkı şifrəni yazın.");

        // Identity qaydaları ilə eynidir (DependencyInjection: rəqəm və kiçik latın hərfi).
        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Yeni şifrəni yazın.")
            .MinimumLength(8).WithMessage("Yeni şifrə ən azı 8 simvol olmalıdır.")
            .MaximumLength(128).WithMessage("Yeni şifrə 128 simvoldan uzun ola bilməz.")
            .Matches("[a-z]").WithMessage("Yeni şifrədə ən azı bir kiçik latın hərfi (a-z) olmalıdır.")
            .Matches("[0-9]").WithMessage("Yeni şifrədə ən azı bir rəqəm olmalıdır.")
            .NotEqual(x => x.CurrentPassword).WithMessage("Yeni şifrə hazırkı şifrədən fərqli olmalıdır.");
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Refresh token boş ola bilməz.");
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Refresh token boş ola bilməz.");
}

public sealed class GoogleLoginRequestValidator : AbstractValidator<GoogleLoginRequest>
{
    public GoogleLoginRequestValidator()
    {
        RuleFor(x => x.IdToken)
            .NotEmpty().WithMessage("Google token göndərilməyib.")
            .MaximumLength(4096).WithMessage("Google token düzgün deyil.");

        RuleFor(x => x.AccountType)
            .IsInEnum().When(x => x.AccountType.HasValue)
            .WithMessage("Hesab növü düzgün deyil.");
    }
}
