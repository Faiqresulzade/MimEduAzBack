using FluentValidation;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Folders;

namespace MimeduAz.Application.Validators;

public sealed class SaveFolderRequestValidator : AbstractValidator<SaveFolderRequest>
{
    public SaveFolderRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Qovluğun adını yazın.").MaximumLength(200);
        RuleFor(x => x.Subject).NotEmpty().WithMessage("Fənni seçin.").MaximumLength(100);
        RuleFor(x => x.Description).NotEmpty().WithMessage("Təsvir yazın.").MaximumLength(3000);
        RuleFor(x => x.Contents)
            .Must(c => c.Sum(line => line.Length + 1) <= 4000).WithMessage("«İçindəkilər» çox uzundur.");
        RuleFor(x => x.Price).InclusiveBetween(1m, 500m).WithMessage("Qiymət 1–500 ₼ arasında olmalıdır.");
        RuleFor(x => x.DurationDays).InclusiveBetween(1, 366).WithMessage("Müddət 1–366 gün olmalıdır.");
        RuleFor(x => x.DriveUrl).Must(BeHttps).WithMessage("Drive linki https:// ilə başlamalıdır.").MaximumLength(1000);
        RuleFor(x => x.GuideVideoUrl).Must(BeHttps).WithMessage("Video linki https:// ilə başlamalıdır.").MaximumLength(1000);
        RuleFor(x => x.ContactPhone)
            .Must(p => string.IsNullOrWhiteSpace(p) || PhoneNumbers.Normalize(p) is not null)
            .WithMessage("WhatsApp nömrəsini düzgün yazın. Məsələn: 050 123 45 67.");

        RuleFor(x => x.ContactPhone)
            .NotEmpty().When(x => x.IsPublished)
            .WithMessage("Saytda göstərmək üçün qrupa əlavə edən şəxsin WhatsApp nömrəsini yazın.");

        // Linksiz satılsa müəllim ödəyib heç nə açmazdı.
        RuleFor(x => x.DriveUrl)
            .NotEmpty().When(x => x.IsPublished)
            .WithMessage("Saytda göstərmək üçün əvvəlcə Drive linkini yazın.");
    }

    private static bool BeHttps(string? url) =>
        string.IsNullOrWhiteSpace(url)
        || (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps);
}

public sealed class GrantFolderRequestValidator : AbstractValidator<GrantFolderRequest>
{
    public GrantFolderRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("E-poçtu düzgün yazın.");
        RuleFor(x => x.Days).InclusiveBetween(1, 366).WithMessage("Müddət 1–366 gün olmalıdır.");
    }
}

public sealed class UpdateDriveEmailRequestValidator : AbstractValidator<UpdateDriveEmailRequest>
{
    public UpdateDriveEmailRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("E-poçtu düzgün yazın.").MaximumLength(256);
    }
}
