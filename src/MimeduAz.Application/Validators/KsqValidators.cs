using FluentValidation;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Ksq;

namespace MimeduAz.Application.Validators;

public sealed class SaveKsqTestRequestValidator : AbstractValidator<SaveKsqTestRequest>
{
    public SaveKsqTestRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Testin adını yazın.").MaximumLength(200);

        RuleFor(x => x.ClosedPoints.Count)
            .InclusiveBetween(1, KsqScoring.MaxClosed)
            .OverridePropertyName(nameof(SaveKsqTestRequest.ClosedPoints))
            .WithMessage($"Qapalı sual sayı 1-{KsqScoring.MaxClosed} aralığında olmalıdır.");

        RuleFor(x => x.OpenPoints.Count)
            .InclusiveBetween(0, KsqScoring.MaxOpen)
            .OverridePropertyName(nameof(SaveKsqTestRequest.OpenPoints))
            .WithMessage($"Açıq sual sayı 0-{KsqScoring.MaxOpen} aralığında olmalıdır.");

        RuleForEach(x => x.ClosedPoints)
            .InclusiveBetween(0, 100).WithMessage("Sualın balı 0-100 aralığında olmalıdır.");

        RuleForEach(x => x.OpenPoints)
            .InclusiveBetween(0, 100).WithMessage("Sualın balı 0-100 aralığında olmalıdır.");

        // Preset və Sərbəst eyni yoxlamadan keçir: açarın hər qapalı sual üçün bir yeri olmalıdır
        // (cavab seçilməyibsə null).
        RuleFor(x => x.KeyA)
            .Must((request, key) => key.Count == request.ClosedPoints.Count)
            .WithMessage("A variantının açarı qapalı sual sayı qədər olmalıdır.");

        RuleFor(x => x.KeyB)
            .Must((request, key) => key.Count == request.ClosedPoints.Count)
            .WithMessage("B variantının açarı qapalı sual sayı qədər olmalıdır.");

        RuleForEach(x => x.KeyA).Must(BeLetterOrNull).WithMessage("Cavab A, B, C, D və ya E olmalıdır.");
        RuleForEach(x => x.KeyB).Must(BeLetterOrNull).WithMessage("Cavab A, B, C, D və ya E olmalıdır.");

        RuleFor(x => x.ClosedStandards)
            .Must(list => list is null || list.Count <= KsqScoring.MaxClosed)
            .WithMessage("Standart siyahısı çox uzundur.");
        RuleForEach(x => x.ClosedStandards)
            .Must(v => v is null || v.Length <= 60).WithMessage("Standart 60 simvoldan uzun ola bilməz.");

        RuleFor(x => x.OpenStandards)
            .Must(list => list is null || list.Count <= KsqScoring.MaxOpen)
            .WithMessage("Standart siyahısı çox uzundur.");
        RuleForEach(x => x.OpenStandards)
            .Must(v => v is null || v.Length <= 60).WithMessage("Standart 60 simvoldan uzun ola bilməz.");

        RuleFor(x => x.OpenQuestions)
            .Must(list => list is null || list.Count <= KsqScoring.MaxOpen)
            .WithMessage($"Ən çox {KsqScoring.MaxOpen} açıq sual ola bilər.");
        RuleForEach(x => x.OpenQuestions).ChildRules(q =>
        {
            q.RuleFor(o => o.Sual).MaximumLength(4000).WithMessage("Sualın mətni 4000 simvoldan uzun ola bilməz.");
            q.RuleFor(o => o.Meyar).MaximumLength(4000).WithMessage("Meyar 4000 simvoldan uzun ola bilməz.");
            q.RuleFor(o => o.Cavab).MaximumLength(6000).WithMessage("Həll 6000 simvoldan uzun ola bilməz.");
        });

        RuleFor(x => x.Fenn).MaximumLength(100).WithMessage("Fənn 100 simvoldan uzun ola bilməz.");
        RuleFor(x => x.KsqNo).MaximumLength(20).WithMessage("KSQ nömrəsi 20 simvoldan uzun ola bilməz.");
    }

    internal static bool BeLetterOrNull(string? value) =>
        value is null || KsqScoring.NormalizeLetter(value) is not null;
}

public sealed class SaveKsqResultRequestValidator : AbstractValidator<SaveKsqResultRequest>
{
    public SaveKsqResultRequestValidator()
    {
        RuleFor(x => x.TestId).NotEmpty().WithMessage("Test seçilməyib.");
        RuleFor(x => x.Variant)
            .Must(v => v is not null && v.Trim().ToUpperInvariant() is "A" or "B")
            .WithMessage("Variant A və ya B olmalıdır.");

        RuleFor(x => x.Sinif).MaximumLength(20).WithMessage("Sinif 20 simvoldan uzun ola bilməz.");
        RuleFor(x => x.Ad).MaximumLength(200).WithMessage("Ad 200 simvoldan uzun ola bilməz.");
        RuleFor(x => x.Kod).MaximumLength(50).WithMessage("Kod 50 simvoldan uzun ola bilməz.");

        RuleFor(x => x.Cavablar.Count)
            .LessThanOrEqualTo(KsqScoring.MaxClosed)
            .OverridePropertyName(nameof(SaveKsqResultRequest.Cavablar))
            .WithMessage($"Ən çox {KsqScoring.MaxClosed} cavab ola bilər.");

        RuleFor(x => x.Aciq.Count)
            .LessThanOrEqualTo(KsqScoring.MaxOpen)
            .OverridePropertyName(nameof(SaveKsqResultRequest.Aciq))
            .WithMessage($"Ən çox {KsqScoring.MaxOpen} açıq sual ola bilər.");

        RuleForEach(x => x.Cavablar)
            .Must(SaveKsqTestRequestValidator.BeLetterOrNull)
            .WithMessage("Cavab A, B, C, D və ya E olmalıdır.");

        RuleFor(x => x.Sehv)
            .Must(list => list is null || list.Count <= KsqScoring.MaxClosed)
            .WithMessage($"Ən çox {KsqScoring.MaxClosed} səhv sual ola bilər.");
        RuleFor(x => x.Sehv)
            .Must((request, list) => list is null || request.Cavablar.Count == 0)
            .WithMessage("Ya cavab hərfləri, ya da səhv sualların nömrələri göndərilməlidir.");
    }
}

public sealed class SaveKsqResultsBulkRequestValidator : AbstractValidator<SaveKsqResultsBulkRequest>
{
    public SaveKsqResultsBulkRequestValidator()
    {
        RuleFor(x => x.Items)
            .NotEmpty().WithMessage("Saxlanacaq nəticə yoxdur.")
            .Must(items => items.Count <= 200).WithMessage("Bir dəfəyə ən çox 200 nəticə saxlamaq olar.");

        RuleForEach(x => x.Items).SetValidator(new SaveKsqResultRequestValidator());
    }
}

public sealed class AssignKsqClassRequestValidator : AbstractValidator<AssignKsqClassRequest>
{
    public AssignKsqClassRequestValidator()
    {
        RuleFor(x => x.TestId).NotEmpty().WithMessage("Test seçilməyib.");
        RuleFor(x => x.Sinif)
            .NotEmpty().WithMessage("Sinfi yazın.")
            .MaximumLength(20).WithMessage("Sinif 20 simvoldan uzun ola bilməz.");
    }
}

public sealed class SaveKsqProfileRequestValidator : AbstractValidator<SaveKsqProfileRequest>
{
    public SaveKsqProfileRequestValidator()
    {
        RuleFor(x => x.School).MaximumLength(300).WithMessage("Məktəbin adı 300 simvoldan uzun ola bilməz.");
        RuleFor(x => x.Teacher).MaximumLength(200).WithMessage("Müəllimin adı 200 simvoldan uzun ola bilməz.");
        RuleFor(x => x.ClassSizes)
            .Must(list => list.Count <= 100).WithMessage("Ən çox 100 sinif ola bilər.");
        RuleForEach(x => x.ClassSizes).ChildRules(c =>
        {
            c.RuleFor(v => v.Sinif).MaximumLength(20).WithMessage("Sinif 20 simvoldan uzun ola bilməz.");
            c.RuleFor(v => v.Count).InclusiveBetween(0, 200).WithMessage("Şagird sayı 0-200 aralığında olmalıdır.");
        });
    }
}
