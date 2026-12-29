using FluentValidation;
using MimeduAz.Contracts.Books;

namespace MimeduAz.Application.Validators;

public sealed class SaveBookRequestValidator : AbstractValidator<SaveBookRequest>
{
    public SaveBookRequestValidator()
    {
        // Sifariş sətrinin adı 200 simvoldur, sonuna say əlavə olunur ("… × 3").
        RuleFor(x => x.Title).NotEmpty().WithMessage("Kitabın adını yazın.").MaximumLength(180);
        RuleFor(x => x.Subject).NotEmpty().WithMessage("Fənni seçin.").MaximumLength(100);
        RuleFor(x => x.Description).NotEmpty().WithMessage("Kitab haqqında məlumat yazın.").MaximumLength(3000);
        RuleFor(x => x.Contents)
            .Must(c => c.Sum(line => line.Length + 1) <= 4000).WithMessage("«Kitabda nə var» çox uzundur.");
        RuleFor(x => x.Price).InclusiveBetween(1m, 500m).WithMessage("Qiymət 1–500 ₼ arasında olmalıdır.");
        RuleFor(x => x.DeliveryFee).InclusiveBetween(0m, 50m).WithMessage("Çatdırılma haqqı 0–50 ₼ arasında olmalıdır.");
        RuleFor(x => x.ExtraDeliveryFee).GreaterThanOrEqualTo(0m).LessThanOrEqualTo(x => x.DeliveryFee)
            .WithMessage("Birgə göndərmə haqqı tək göndərmədən çox ola bilməz.");
    }
}

public sealed class ShipBookOrderRequestValidator : AbstractValidator<ShipBookOrderRequest>
{
    public ShipBookOrderRequestValidator()
    {
        RuleFor(x => x.TrackingCode).MaximumLength(50).WithMessage("İzləmə kodu çox uzundur.");
    }
}
