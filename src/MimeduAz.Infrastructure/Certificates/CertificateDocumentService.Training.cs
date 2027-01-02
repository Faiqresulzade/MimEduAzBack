using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Entities;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace MimeduAz.Infrastructure.Certificates;

/// <summary>
/// MİM-in təlim sertifikatı (istifadəçinin təsdiqlədiyi görünüş, yanvar 2027): dalğalı firuzəyi nazik
/// çərçivə, loqo, imza, möhür, QR. Çərçivə hazır şəkildir (certificate-frame.jpg).
/// Yerlər 1123×794 px maketin ölçüləridir və A4-ə <see cref="Px"/> ilə çevrilir.
/// </summary>
public sealed partial class CertificateDocumentService
{
    private const string Serif = "Playfair Display";
    private const string Ink = "#0A3A50";
    private const string NameGold = "#A9813A";
    private const float Px = 841.89f / 1123f;

    private static readonly byte[] Frame = ReadEmbeddedImage("certificate-frame.jpg")!;
    private static readonly byte[] FullLogo = ReadEmbeddedImage("logo-full.png")!;

    private void ComposeTrainingPage(
        PageDescriptor page, Certificate certificate, TrainingCertificateDesign design, byte[] qr)
    {
        page.DefaultTextStyle(x => x.FontFamily(Serif).FontColor(Ink).LineHeight(1.1f));
        page.Background().Image(Frame).FitUnproportionally();

        var holder = certificate.User?.FullName;

        page.Content().Layers(layers =>
        {
            layers.PrimaryLayer().Extend();

            IContainer At(float left, float top, float width, float height) => layers.Layer()
                .PaddingLeft(left * Px).PaddingTop(top * Px)
                .Width(width * Px).Height(height * Px);

            At(491, 50, 141, 131).Image(FullLogo).FitArea();

            At(111, 196, 901, 100).AlignCenter().AlignMiddle()
                .Text("SERTİFİKAT").FontSize(74 * Px).Bold().LetterSpacing(0.16f);

            // Uzun mətn və uzun ad kiçilir, səhifədən daşmır.
            At(150, 300, 823, 92).AlignCenter().AlignMiddle().ScaleToFit()
                .Text(design.Body).FontSize(20.5f * Px).LineHeight(1.35f).AlignCenter();

            At(185, 396, 753, 88).AlignCenter().AlignBottom().ScaleToFit()
                .Text(string.IsNullOrWhiteSpace(holder) ? "—" : holder)
                .FontSize(66 * Px).Italic().FontColor(NameGold).AlignCenter();

            At(171, 490, 781, 2).Background(Ink);

            At(361, 499, 401, 32).AlignCenter().Text("təltif edilir").FontSize(20 * Px);

            // ---------- Sol: imza ----------
            At(130, 554, 440, 30).AlignCenter()
                .Text("Müəllimlərin İnkişaf Mərkəzinin təsisçisi").FontSize(18.5f * Px);
            At(150, 583, 400, 32).AlignCenter()
                .Text(_options.SignatureName).FontSize(21 * Px).Bold().LetterSpacing(0.05f);

            if (design.Signature is not null)
            {
                At(265, 612, 170, 94).AlignCenter().AlignMiddle().Image(design.Signature).FitArea();
            }

            At(220, 698, 260, 2).Background(Ink);
            At(220, 704, 260, 24).AlignCenter()
                .Text((certificate.IssuedAt + TimeSpan.FromHours(4)).ToString("dd.MM.yyyy", Culture)).FontSize(14 * Px);

            // ---------- Orta: QR ----------
            At(589, 586, 76, 76).Image(qr).FitArea();
            At(547, 666, 160, 40).AlignCenter().Text(text =>
            {
                text.AlignCenter();
                text.DefaultTextStyle(x => x.FontSize(10.5f * Px).LineHeight(1.3f));
                text.Line($"№ {certificate.Code}").Bold();
                text.Span("mimedu.az-da yoxlayın");
            });

            // ---------- Sağ: möhür ----------
            if (design.Stamp is not null)
            {
                At(752, 534, 176, 176).Image(design.Stamp).FitArea();
            }
        });
    }
}
