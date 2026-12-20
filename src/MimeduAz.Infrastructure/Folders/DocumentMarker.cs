using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.CustomProperties;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.VariantTypes;
using MimeduAz.Application.Common.Interfaces;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using A = DocumentFormat.OpenXml.Drawing;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace MimeduAz.Infrastructure.Folders;

/// <summary>
/// Sənədə iz qoyur. Üç qat:
/// 1) faylın xassələrində tam iz (MimeduTrace) — kod + istifadəçi Id-si;
/// 2) PDF: hər səhifənin altında kiçik boz kod + görünməz mətn; Word: mətnin bir neçə yerində
///    görünməz (sıfır enli) simvollarla yazılmış kod — mətni başqa fayla köçürsələr də gedir;
/// 3) Word: sonda gizli (vanish) mətn. PowerPoint: slaydların mətnində görünməz kod.
/// </summary>
public sealed partial class DocumentMarker : IDocumentMarker
{
    private const string PropertyName = "MimeduTrace";
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const char Zero = '\u200B', One = '\u200C', Edge = '\u2060', Start = '\u200D';

    private static readonly object FontLock = new();
    private static bool _fontsReady;

    // ---------------- PDF ----------------

    public byte[] MarkPdf(byte[] pdf, TraceMark mark)
    {
        EnsureFonts();
        using var input = new MemoryStream(pdf);
        using var doc = PdfReader.Open(input, PdfDocumentOpenMode.Modify);

        doc.Info.Elements.SetString("/" + PropertyName, mark.Payload);
        var visible = new XFont(MarkerFontResolver.Family, 5.5);
        var hidden = new XFont(MarkerFontResolver.Family, 1);
        var gray = new XSolidBrush(XColor.FromArgb(255, 165, 165, 165));
        var invisible = new XSolidBrush(XColor.FromArgb(0, 255, 255, 255));
        var label = $"MM-{mark.Code[..4]}-{mark.Code[4..]}";

        foreach (var page in doc.Pages)
        {
            using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            var w = gfx.PageSize.Width;
            var h = gfx.PageSize.Height;
            var size = gfx.MeasureString(label, visible);
            gfx.DrawString(label, visible, gray, w - size.Width - 14, h - 8);
            gfx.DrawString(mark.Payload, hidden, invisible, 4, h - 2);
        }

        using var output = new MemoryStream();
        doc.Save(output, false);
        return output.ToArray();
    }

    private static void EnsureFonts()
    {
        if (_fontsReady) return;
        lock (FontLock)
        {
            if (_fontsReady) return;
            if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new MarkerFontResolver();
            _fontsReady = true;
        }
    }

    /// <summary>Linux konteynerində sistem şrifti yoxdur — sertifikat üçün daxil edilmiş NotoSans işlədilir.</summary>
    private sealed class MarkerFontResolver : IFontResolver
    {
        public const string Family = "MimeduMark";
        private static byte[]? _font;

        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) => new("NotoSans-Regular");

        public byte[]? GetFont(string faceName)
        {
            if (_font is not null) return _font;
            var asm = Assembly.GetExecutingAssembly();
            var name = asm.GetManifestResourceNames().First(n => n.EndsWith("NotoSans-Regular.ttf", StringComparison.Ordinal));
            using var s = asm.GetManifestResourceStream(name)!;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return _font = ms.ToArray();
        }
    }

    // ---------------- Office ----------------

    public byte[] MarkOffice(byte[] content, string extension, TraceMark mark)
    {
        using var ms = new MemoryStream();
        ms.Write(content);
        ms.Position = 0;

        switch (extension)
        {
            case "docx":
                using (var doc = WordprocessingDocument.Open(ms, true))
                {
                    SetProperty(doc.CustomFilePropertiesPart ?? doc.AddCustomFilePropertiesPart(), mark.Payload);
                    MarkWordText(doc, mark);
                }
                break;
            case "xlsx":
                using (var doc = SpreadsheetDocument.Open(ms, true))
                {
                    SetProperty(doc.CustomFilePropertiesPart ?? doc.AddCustomFilePropertiesPart(), mark.Payload);
                }
                break;
            case "pptx":
                using (var doc = PresentationDocument.Open(ms, true))
                {
                    SetProperty(doc.CustomFilePropertiesPart ?? doc.AddCustomFilePropertiesPart(), mark.Payload);
                    MarkSlidesText(doc, mark);
                }
                break;
            default:
                throw new NotSupportedException(extension);
        }
        return ms.ToArray();
    }

    private static void SetProperty(CustomFilePropertiesPart part, string payload)
    {
        part.Properties ??= new Properties();
        var props = part.Properties;
        foreach (var old in props.Elements<CustomDocumentProperty>().Where(p => p.Name == PropertyName).ToList())
        {
            old.Remove();
        }
        var pid = props.Elements<CustomDocumentProperty>().Select(p => p.PropertyId?.Value ?? 1).DefaultIfEmpty(1).Max() + 1;
        props.AppendChild(new CustomDocumentProperty
        {
            FormatId = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}",
            PropertyId = pid,
            Name = PropertyName,
            VTLPWSTR = new VTLPWSTR(payload),
        });
        props.Save();
    }

    private static void MarkWordText(WordprocessingDocument doc, TraceMark mark)
    {
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body is null) return;

        var zw = Encode(mark.Code);
        var texts = body.Descendants<W.Text>().Where(t => t.Text.Length >= 12 && t.Text.Contains(' ')).ToList();
        if (texts.Count > 0)
        {
            // Sənəd boyu 8 yerə qədər səpələnir — bir hissəni köçürsələr də iz qalsın.
            var count = Math.Min(8, texts.Count);
            for (var i = 0; i < count; i++)
            {
                var t = texts[i * texts.Count / count];
                var at = t.Text.IndexOf(' ');
                t.Text = t.Text.Insert(at + 1, zw);
                t.Space = SpaceProcessingModeValues.Preserve;
            }
        }

        var last = body.Elements<W.Paragraph>().LastOrDefault();
        var hiddenRun = new W.Run(
            new W.RunProperties(new W.Vanish(), new W.FontSize { Val = "2" }),
            new W.Text(" " + mark.Payload) { Space = SpaceProcessingModeValues.Preserve });
        if (last is not null) last.AppendChild(hiddenRun);
        else body.AppendChild(new W.Paragraph(hiddenRun));

        doc.MainDocumentPart!.Document.Save();
    }

    /// <summary>PowerPoint: slaydların mətninə görünməz kod (hər slaydda bir yerə, 12 slayda qədər).</summary>
    private static void MarkSlidesText(PresentationDocument doc, TraceMark mark)
    {
        var zw = Encode(mark.Code);
        var slides = doc.PresentationPart?.SlideParts.ToList() ?? new List<SlidePart>();
        foreach (var slide in slides.Take(12))
        {
            var text = slide.Slide?.Descendants<A.Text>().FirstOrDefault(t => t.Text.Contains(' '));
            if (text is null) continue;
            var at = text.Text.IndexOf(' ');
            text.Text = text.Text.Insert(at + 1, zw);
            slide.Slide!.Save();
        }
    }

    // ---------------- Oxuma ----------------

    public IReadOnlyList<FoundTrace> Read(byte[] content, string fileName)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        var found = new List<FoundTrace>();
        var isPdf = content.Length > 4 && content[0] == '%' && content[1] == 'P' && content[2] == 'D' && content[3] == 'F';
        var isZip = content.Length > 2 && content[0] == 'P' && content[1] == 'K';

        if (isPdf)
        {
            try
            {
                using var ms = new MemoryStream(content);
                using var doc = PdfReader.Open(ms, PdfDocumentOpenMode.Import);
                AddPayload(found, doc.Info.Elements.GetString("/" + PropertyName), "PDF faylının xassələri");
            }
            catch
            {
                // Pozulmuş/şifrəli PDF — xam baytlarda axtarılır.
            }
            AddPayloads(found, Encoding.Latin1.GetString(content), "PDF-in içi");
        }
        else if (isZip)
        {
            using var ms = new MemoryStream(content);
            if (ext == "xlsx")
            {
                using var doc = SpreadsheetDocument.Open(ms, false);
                ReadProperty(found, doc.CustomFilePropertiesPart);
            }
            else if (ext == "pptx")
            {
                using var doc = PresentationDocument.Open(ms, false);
                ReadProperty(found, doc.CustomFilePropertiesPart);
                var text = string.Concat(doc.PresentationPart?.SlideParts
                    .SelectMany(sp => sp.Slide?.Descendants<A.Text>().Select(t => t.Text) ?? Array.Empty<string>())
                    ?? Array.Empty<string>());
                found.AddRange(ReadText(text).Select(f => f with { Where = "slaydların mətni" }));
            }
            else
            {
                using var doc = WordprocessingDocument.Open(ms, false);
                ReadProperty(found, doc.CustomFilePropertiesPart);
                var text = string.Concat(doc.MainDocumentPart?.Document?.Body?.Descendants<W.Text>().Select(t => t.Text)
                                         ?? Array.Empty<string>());
                found.AddRange(ReadText(text).Select(f => f with { Where = "Word mətninin içi" }));
            }
        }
        else
        {
            found.AddRange(ReadText(Encoding.UTF8.GetString(content)));
        }

        return found.DistinctBy(f => (f.Code, f.UserId)).ToList();
    }

    private static void ReadProperty(List<FoundTrace> found, CustomFilePropertiesPart? part)
    {
        var value = part?.Properties?.Elements<CustomDocumentProperty>()
            .FirstOrDefault(p => p.Name == PropertyName)?.VTLPWSTR?.Text;
        AddPayload(found, value, "faylın xassələri");
    }

    public IReadOnlyList<FoundTrace> ReadText(string text)
    {
        var found = new List<FoundTrace>();
        if (string.IsNullOrEmpty(text)) return found;

        AddPayloads(found, text, "gizli mətn");
        foreach (Match m in ZeroWidthRegex().Matches(text))
        {
            var code = Decode(m.Groups[1].Value);
            if (code is not null) found.Add(new FoundTrace(code, null, "görünməz simvollar"));
        }
        foreach (Match m in LabelRegex().Matches(text.ToUpperInvariant()))
        {
            found.Add(new FoundTrace(m.Groups[1].Value + m.Groups[2].Value, null, "səhifənin altındakı kod"));
        }
        var trimmed = text.Trim().ToUpperInvariant().Replace("-", "");
        if (found.Count == 0 && trimmed.Length == 8 && trimmed.All(c => Alphabet.Contains(c)))
        {
            found.Add(new FoundTrace(trimmed, null, "yazılmış kod"));
        }
        return found.DistinctBy(f => (f.Code, f.UserId)).ToList();
    }

    private static void AddPayloads(List<FoundTrace> found, string text, string where)
    {
        foreach (Match m in PayloadRegex().Matches(text)) AddPayload(found, m.Value, where);
    }

    private static void AddPayload(List<FoundTrace> found, string? payload, string where)
    {
        if (string.IsNullOrWhiteSpace(payload)) return;
        var m = PayloadRegex().Match(payload);
        if (!m.Success) return;
        found.Add(new FoundTrace(m.Groups[1].Value, Guid.TryParseExact(m.Groups[2].Value, "N", out var id) ? id : null, where));
    }

    private static string Encode(string code)
    {
        var sb = new StringBuilder().Append(Edge).Append(Start);
        foreach (var c in code)
        {
            var v = Alphabet.IndexOf(c);
            for (var b = 4; b >= 0; b--) sb.Append(((v >> b) & 1) == 1 ? One : Zero);
        }
        return sb.Append(Edge).ToString();
    }

    private static string? Decode(string bits)
    {
        if (bits.Length != 40) return null;
        var chars = new char[8];
        for (var i = 0; i < 8; i++)
        {
            var v = 0;
            for (var b = 0; b < 5; b++) v = (v << 1) | (bits[i * 5 + b] == One ? 1 : 0);
            chars[i] = Alphabet[v];
        }
        return new string(chars);
    }

    [GeneratedRegex(@"MIMEDU\|([0-9A-HJKMNP-TV-Z]{8})\|([0-9a-f]{32})")]
    private static partial Regex PayloadRegex();

    [GeneratedRegex("\u2060\u200D([\u200B\u200C]{40})\u2060")]
    private static partial Regex ZeroWidthRegex();

    [GeneratedRegex(@"MM-([0-9A-HJKMNP-TV-Z]{4})-([0-9A-HJKMNP-TV-Z]{4})")]
    private static partial Regex LabelRegex();
}
