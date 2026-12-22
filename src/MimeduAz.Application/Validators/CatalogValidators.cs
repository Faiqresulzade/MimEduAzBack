using FluentValidation;
using MimeduAz.Application.Common;
using MimeduAz.Contracts.Blog;
using MimeduAz.Contracts.Carts;
using MimeduAz.Contracts.Certificates;
using MimeduAz.Contracts.Quizzes;
using MimeduAz.Contracts.Resources;
using MimeduAz.Contracts.Trainings;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Validators;

public sealed class CreateResourceRequestValidator : AbstractValidator<CreateResourceRequest>
{
    public CreateResourceRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Resursun adı boş ola bilməz.")
            .MaximumLength(200).WithMessage("Resursun adı 200 simvoldan uzun ola bilməz.");

        RuleFor(x => x.Subject)
            .NotEmpty().WithMessage("Fənn seçilməlidir.")
            .MaximumLength(100);

        RuleFor(x => x.Grade)
            .InclusiveBetween(1, 11).WithMessage("Sinif 1 ilə 11 arasında olmalıdır.");

        RuleFor(x => x.Type)
            .IsInEnum().WithMessage("Resurs növü düzgün deyil.")
            .Must(t => t is not (ResourceType.Video or ResourceType.ExternalLink))
            .WithMessage("Video və xarici link resursları fayl yükləmə ilə deyil, /resources/link endpoint-i ilə yaradılır.");

        RuleFor(x => x.Price)
            .Must((x, price) => ResourcePriceLimits.IsAllowed(x.Type, price)).When(x => x.IsPaid)
            .WithMessage(x => ResourcePriceLimits.Message(x.Type));
    }
}

public sealed class CreateTrainingRequestValidator : AbstractValidator<CreateTrainingRequest>
{
    public CreateTrainingRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Təlimin adı boş ola bilməz.").MaximumLength(200);
        RuleFor(x => x.Format).IsInEnum().WithMessage("Təlim formatı düzgün deyil.");
        RuleFor(x => x.Description).NotEmpty().WithMessage("Təsvir boş ola bilməz.").MaximumLength(2000);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).WithMessage("Qiymət mənfi ola bilməz.");
        RuleFor(x => x.DurationHours).GreaterThan(0).WithMessage("Müddət 0-dan böyük olmalıdır.");
        RuleFor(x => x.MetaLabel).NotEmpty().WithMessage("Meta etiket boş ola bilməz.").MaximumLength(100);

        RuleFor(x => x.SeatLimit)
            .GreaterThan(0).When(x => x.SeatLimit.HasValue)
            .WithMessage("Yer limiti 0-dan böyük olmalıdır.");

        RuleFor(x => x.SeatLimit)
            .NotNull().When(x => x.Format == TrainingFormat.Live)
            .WithMessage("Canlı təlim üçün yer limiti göstərilməlidir.");

        RuleFor(x => x.EndDate)
            .Must((x, end) => x.StartDate.HasValue && end >= x.StartDate)
            .When(x => x.EndDate.HasValue)
            .WithMessage("Bitmə tarixi başlama tarixindən əvvəl ola bilməz.");

        RuleForEach(x => x.Lessons).SetValidator(new CreateTrainingLessonRequestValidator());
    }
}

public sealed class AddCartItemRequestValidator : AbstractValidator<AddCartItemRequest>
{
    public AddCartItemRequestValidator()
    {
        RuleFor(x => x.ItemType).IsInEnum().WithMessage("Məhsul növü düzgün deyil.");
        RuleFor(x => x.ItemId).NotEmpty().WithMessage("Məhsul id-si boş ola bilməz.");
    }
}

public sealed class CreateQuizRequestValidator : AbstractValidator<CreateQuizRequest>
{
    public CreateQuizRequestValidator()
    {
        RuleFor(x => x.PassPercent)
            .InclusiveBetween(1, 100).WithMessage("Keçid balı 1 ilə 100 arasında olmalıdır.");

        RuleFor(x => x.Mode)
            .Must(m => m is "append" or "replace")
            .WithMessage("Mode yalnız \"append\" və ya \"replace\" ola bilər.");

        RuleFor(x => x.Questions)
            .NotEmpty().WithMessage("Ən azı bir sual göndərilməlidir.");

        RuleForEach(x => x.Questions).SetValidator(new CreateQuizQuestionRequestValidator());
    }
}

public sealed class CreateQuizQuestionRequestValidator : AbstractValidator<CreateQuizQuestionRequest>
{
    public CreateQuizQuestionRequestValidator()
    {
        RuleFor(x => x.QuestionText)
            .NotEmpty().WithMessage("Sual mətni boş ola bilməz.")
            .MaximumLength(500);

        RuleFor(x => x.Options)
            .Must(o => o.Count >= 2).WithMessage("Hər sualda ən azı 2 variant olmalıdır.")
            .Must(o => o.All(x => !string.IsNullOrWhiteSpace(x))).WithMessage("Variantlar boş ola bilməz.");

        RuleFor(x => x)
            .Must(q => q.CorrectOptionIndex >= 0 && q.CorrectOptionIndex < q.Options.Count)
            .WithMessage("Düzgün variantın indeksi variantlar sırasından kənardadır.")
            .OverridePropertyName(nameof(CreateQuizQuestionRequest.CorrectOptionIndex));
    }
}

public sealed class SubmitQuizRequestValidator : AbstractValidator<SubmitQuizRequest>
{
    public SubmitQuizRequestValidator()
    {
        RuleFor(x => x.Answers).NotEmpty().WithMessage("Cavablar boş ola bilməz.");

        RuleForEach(x => x.Answers).ChildRules(a =>
        {
            a.RuleFor(x => x.QuestionId).NotEmpty().WithMessage("Sual id-si boş ola bilməz.");
            a.RuleFor(x => x.SelectedIndex).GreaterThanOrEqualTo(0).WithMessage("Seçilmiş variant düzgün deyil.");
        });
    }
}

public sealed class IssueCertificateRequestValidator : AbstractValidator<IssueCertificateRequest>
{
    public IssueCertificateRequestValidator()
    {
        RuleFor(x => x.UserFullName).NotEmpty().When(x => string.IsNullOrWhiteSpace(x.UserEmail))
            .WithMessage("İstifadəçinin e-poçtunu və ya adını yazın.").MaximumLength(150);
        RuleFor(x => x.UserEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.UserEmail))
            .WithMessage("E-poçtu düzgün yazın.");
        RuleFor(x => x.TrainingId).NotEmpty().WithMessage("Təlim seçilməlidir.");
    }
}

public sealed class SaveBlogPostRequestValidator : AbstractValidator<SaveBlogPostRequest>
{
    public SaveBlogPostRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Başlıq boş ola bilməz.").MaximumLength(250);
        RuleFor(x => x.Tag).NotEmpty().WithMessage("Etiket boş ola bilməz.").MaximumLength(60);
        RuleFor(x => x.ReadTime).NotEmpty().WithMessage("Oxunma müddəti boş ola bilməz.").MaximumLength(20);
        RuleFor(x => x.Excerpt).NotEmpty().WithMessage("Qısa təsvir boş ola bilməz.").MaximumLength(600);

        RuleFor(x => x.Body)
            .Must(b => b.Any(p => !string.IsNullOrWhiteSpace(p)))
            .WithMessage("Ən azı bir paraqraf olmalıdır.");
    }
}

public sealed class CreateTrainingLessonRequestValidator : AbstractValidator<CreateTrainingLessonRequest>
{
    public CreateTrainingLessonRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Dərsin başlığı boş ola bilməz.").MaximumLength(200);
        RuleFor(x => x.Description).NotNull().MaximumLength(2000);

        RuleFor(x => x.VideoUrl)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri)
                         && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .When(x => !string.IsNullOrWhiteSpace(x.VideoUrl))
            .WithMessage("Video linki tam URL olmalıdır (http:// və ya https:// ilə).");

        RuleFor(x => x.DurationMinutes)
            .InclusiveBetween(1, 600).When(x => x.DurationMinutes.HasValue)
            .WithMessage("Dərsin müddəti 1 ilə 600 dəqiqə arasında olmalıdır.");
    }
}

public sealed class PublishRecordingRequestValidator : AbstractValidator<PublishRecordingRequest>
{
    public PublishRecordingRequestValidator()
    {
        RuleFor(x => x.VideoUrl)
            .MaximumLength(1000)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri)
                         && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .WithMessage("Videoyazının tam linkini yazın (https:// ilə).");

        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).When(x => x.Price.HasValue)
            .WithMessage("Qiymət mənfi ola bilməz.");
    }
}

public sealed class SaveTrainingLessonsRequestValidator : AbstractValidator<SaveTrainingLessonsRequest>
{
    public SaveTrainingLessonsRequestValidator()
    {
        RuleFor(x => x.Mode)
            .Must(m => m is "append" or "replace")
            .WithMessage("Mode yalnız \"append\" və ya \"replace\" ola bilər.");

        RuleFor(x => x.Lessons).NotEmpty().When(x => x.Mode != "replace").WithMessage("Ən azı bir dərs göndərilməlidir.");
        RuleForEach(x => x.Lessons).SetValidator(new CreateTrainingLessonRequestValidator());
    }
}

public sealed class CreateResourceLinkRequestValidator : AbstractValidator<CreateResourceLinkRequest>
{
    public CreateResourceLinkRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Resursun adı boş ola bilməz.")
            .MaximumLength(200);

        RuleFor(x => x.Subject)
            .NotEmpty().WithMessage("Fənn seçilməlidir.")
            .MaximumLength(100);

        RuleFor(x => x.Grade)
            .InclusiveBetween(1, 11).WithMessage("Sinif 1 ilə 11 arasında olmalıdır.");

        RuleFor(x => x.Type)
            .Must(t => t is ResourceType.Video or ResourceType.ExternalLink)
            .WithMessage("Bu endpoint yalnız Video və ExternalLink tipləri üçündür.");

        RuleFor(x => x.ExternalUrl)
            .NotEmpty().WithMessage("Link boş ola bilməz.")
            .MaximumLength(1000)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri)
                         && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .WithMessage("Link tam URL olmalıdır (http:// və ya https:// ilə).");

        // Xarici link paylaşıldıqdan sonra nəzarət mümkün olmadığı üçün satıla bilməz.
        RuleFor(x => x.IsPaid)
            .Equal(false).When(x => x.Type == ResourceType.ExternalLink)
            .WithMessage("Xarici link resursu yalnız pulsuz ola bilər.");

        RuleFor(x => x.Price)
            .Must((x, price) => ResourcePriceLimits.IsAllowed(x.Type, price)).When(x => x.IsPaid)
            .WithMessage(x => ResourcePriceLimits.Message(x.Type));
    }
}

public sealed class UpdateTrainingRequestValidator : AbstractValidator<UpdateTrainingRequest>
{
    public UpdateTrainingRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Təlimin adı boş ola bilməz.").MaximumLength(200);
        RuleFor(x => x.Format).IsInEnum().WithMessage("Təlim formatı düzgün deyil.");
        RuleFor(x => x.Description).NotEmpty().WithMessage("Təsvir boş ola bilməz.").MaximumLength(2000);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).WithMessage("Qiymət mənfi ola bilməz.");
        RuleFor(x => x.DurationHours).GreaterThan(0).WithMessage("Müddət 0-dan böyük olmalıdır.");
        RuleFor(x => x.MetaLabel).NotEmpty().WithMessage("Meta etiket boş ola bilməz.").MaximumLength(100);

        RuleFor(x => x.SeatLimit)
            .GreaterThan(0).When(x => x.SeatLimit.HasValue)
            .WithMessage("Yer limiti 0-dan böyük olmalıdır.");

        RuleFor(x => x.SeatLimit)
            .NotNull().When(x => x.Format == TrainingFormat.Live)
            .WithMessage("Canlı təlim üçün yer limiti göstərilməlidir.");

        RuleFor(x => x.EndDate)
            .Must((x, end) => x.StartDate.HasValue && end >= x.StartDate)
            .When(x => x.EndDate.HasValue)
            .WithMessage("Bitmə tarixi başlama tarixindən əvvəl ola bilməz.");
    }
}
