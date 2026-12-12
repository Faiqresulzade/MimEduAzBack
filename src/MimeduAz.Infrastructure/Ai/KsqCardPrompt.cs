namespace MimeduAz.Infrastructure.Ai;

/// <summary>
/// Vision modelə göndərilən təlimat (claude.ai-dəki KSQ artifaktı ilə eyni qaydalar).
/// Cavab yalnız JSON obyekt olmalıdır.
/// </summary>
internal static class KsqCardPrompt
{
    public static string Build(int closedCount, int openCount)
    {
        var n = closedCount;
        var m = openCount;
        var openLine = m > 0
            ? $"It also has {m} open question(s) numbered {n + 1}..{n + m}; the teacher may have written a score for them in a bal table or next to the question."
            : "It has no open questions.";

        return $$"""
            You are reading a photo of a student's answer sheet for a school chemistry/science test in Azerbaijan (KSQ).
            The test has {{n}} closed (multiple-choice) questions numbered 1..{{n}}, each with five options A B C D E.
            {{openLine}}
            The sheet may be: (a) a bubble answer card ("cavab kartı") with rows of A–E circles, where the student shaded, filled, ticked or crossed one circle per question; or (b) the test page itself, where the student circled or marked a letter next to each question. Read whichever is present. If both are present, prefer the answer card.
            It may also contain: the student's handwritten name ("Şagirdin adı və soyadı" / "Ad Soyad"), a variant mark (A or B — a shaded variant circle, or written "A variantı"/"B variantı"), and a student code grid ("kodlaşdırma bölməsi", digit columns 0–9 with shaded digits).
            Rules:
            - For each closed question 1..{{n}}, give the ONE marked letter. Printed letters inside empty circles are NOT answers.
            - If the question row is visible and the student left it EMPTY (no option marked at all), use "-". Students often skip questions; this is normal and NOT unclear.
            - If two or more options are marked, or the mark is genuinely ambiguous, use "X".
            - Use null ONLY if that question's row is cut off or not visible in the photo.
            - Erased or crossed-out marks with a clear new mark: use the new mark.
            - Read the code grid top-to-bottom per column into a digit string; null if absent.
            - Keep Azerbaijani letters in the name (ə, ı, ö, ü, ğ, ş, ç, İ).
            Reply with ONLY this JSON, no other text:
            {"ad": string|null, "variant": "A"|"B"|null, "kod": string|null, "cavablar": [{{n}} items, each "A"|"B"|"C"|"D"|"E"|"-"|"X"|null], "aciq": [{{m}} items, number|null], "eminlik": "yüksək"|"orta"|"aşağı", "qeyd": "short note in Azerbaijani about blur, cut-off rows or unclear marks, or empty string"}
            """;
    }
}
