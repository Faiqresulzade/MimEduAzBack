using FluentValidation;
using MimeduAz.Contracts.Verification;

namespace MimeduAz.Application.Validators;

public sealed class SubmitTeacherVerificationRequestValidator : AbstractValidator<SubmitTeacherVerificationRequest>
{
    public SubmitTeacherVerificationRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Ad və soyadınızı yazın.")
            .MinimumLength(5).WithMessage("Ad və soyadınızı tam yazın.")
            .MaximumLength(150);
        RuleFor(x => x.Subject).NotEmpty().WithMessage("Fənni seçin.").MaximumLength(100);
        RuleFor(x => x.School).MaximumLength(200);
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.DocumentType).IsInEnum();
    }
}
