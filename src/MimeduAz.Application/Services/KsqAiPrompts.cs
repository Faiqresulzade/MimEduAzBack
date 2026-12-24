using System.Globalization;

namespace MimeduAz.Application.Services;

/// <summary>
/// KSQ AI köməkçilərinin təlimatları. Mətnlər claude.ai-dəki "KSQ Cavab Kartı Yoxlama" artifaktı ilə eynidir —
/// frontend cavabı həmin JSON formatında gözləyir.
/// </summary>
public static class KsqAiPrompts
{
    /// <summary>Sənədin mənbəyinin təsviri: şəkillər, Word mətni və ya hər ikisi.</summary>
    public static string Source(int imageCount, bool hasText)
    {
        if (imageCount == 0)
        {
            return "the full text of a Word file (tables shown as | cell | cell | rows)";
        }

        var photos = imageCount == 1 ? "a photo of a page" : $"photos of {imageCount} page(s), in order";
        return hasText ? photos + " plus the text of a Word file" : photos;
    }

    public static string Key(string source) => $$"""
        Below is {{source}} of a school test (KSQ — kiçik summativ qiymətləndirmə, Azerbaijan), in Azerbaijani or Russian.
        Find the TEACHER'S ANSWER KEY: a section or table titled e.g. "Açar", "Cavab açarı", "Düzgün cavablar", "Cavablar", "Ключ", "Ответы", listing question numbers with the correct letter A–E.
        IGNORE the student answer card ("cavab kartı"/"бланк ответов") — it prints every letter A B C D E for each question and contains no answers. Do not guess answers by solving the questions.
        Also find, if the document states them: the test title, which variant this is (A or B), the closed (multiple-choice) questions and the open questions, and the points ("bal", "bal bölgüsü", "баллы") for each question.
        If the document contains keys for BOTH variants, return both.
        Reply with ONLY this JSON:
        {"variantlar":[{"ad": string|null, "variant": "A"|"B"|null, "qapali":[{"n": number, "cavab": "A"|"B"|"C"|"D"|"E"|null, "bal": number|null, "standart": string|null}], "aciq":[{"n": number, "bal": number|null, "standart": string|null, "sual": string|null, "meyar": string|null, "cavab": string|null}]}], "qeyd": "short note in Azerbaijani, or empty string"}
        For open questions: "sual" = the question text as printed; "meyar" = ONLY if the document prints an assessment-criteria table or list for that question ("meyar", "qiymətləndirmə meyarı", "критерии"), copy it exactly as printed, each criterion with its points, one per line like "1) ... — 6 bal"; if no criteria are printed for that question, "meyar" MUST be null. NEVER write criteria yourself — not from the curriculum standards, learning outcomes, the question text or the answer. "cavab" = the correct answer or model solution ONLY if the teacher's key prints it, else null.
        "standart" is the curriculum standard code printed next to that question (e.g. "1.1.2"), or null.
        List every closed question in order. Use null where something is not stated.
        """;

    public static string Solve(string source) => $$"""
        You are an experienced school teacher in Azerbaijan. Below is {{source}} of a test (KSQ) in chemistry or another school subject, in Azerbaijani or Russian. There is NO answer key — you must SOLVE it.
        For every closed (multiple-choice) question, work it out carefully and pick the ONE correct option A–E. Follow the school curriculum and the conventions of Azerbaijani textbooks. Use the data given in the question (e.g. relative atomic masses); if none is given, use standard rounded school values.
        Rate your confidence per question: "yüksək" when you are sure, "orta" when the question or a figure is partly unclear, "aşağı" when the image is unreadable, a needed picture/table is missing, or the question seems to have no correct option or more than one.
        Also note the test title, the variant (A or B) if printed, the open (written) questions by number, and the points (bal) per question if printed. Do not solve open questions.
        Reply with ONLY this JSON:
        {"variantlar":[{"ad": string|null, "variant": "A"|"B"|null, "qapali":[{"n": number, "cavab": "A"|"B"|"C"|"D"|"E"|null, "bal": number|null, "eminlik": "yüksək"|"orta"|"aşağı", "standart": string|null}], "aciq":[{"n": number, "bal": number|null, "standart": string|null, "sual": string|null, "meyar": string|null, "cavab": string|null}]}], "qeyd": "short note in Azerbaijani (e.g. which pages/questions were cut off), or empty string"}
        For open questions: "sual" = the question text; "meyar" = ALWAYS null (the teacher enters the criteria herself — never write criteria, not from the standards, the question or your solution); "cavab" = YOUR OWN short worked solution with the final answer, written in Azerbaijani.
        List every closed question in order; use null for an answer only if the question is unreadable.
        """;

    public static string Criteria(int questionNo, decimal maxPoints, int imageCount) => $$"""
        Below {{(imageCount > 1 ? "are photos" : "is a photo")}} of the assessment criteria ("meyar", "qiymətləndirmə meyarları", "критерии оценивания") for open question {{questionNo}} of a school test (KSQ, Azerbaijan). Maximum points for this question: {{Num(maxPoints)}}.
        Copy faithfully, in the original language (Azerbaijani or Russian):
        - "meyar": every criterion with its points, one per line, like "1) Reaksiya tənliyini düzgün yazır — 6 bal". If the table gives levels (e.g. full / partial / none) keep them on the criterion's line.
        - "sual": the question text, if it is visible in the photo, else null.
        - "cavab": the correct answer or model solution, ONLY if it is printed, else null. Do not solve the question.
        - "cem": the sum of the criteria points, a number.
        Write chemical formulas as they are printed. Copy ONLY what is written in the photo: do not add any criterion, point value or level that is not there, do not derive criteria from standards or from the question, and do not solve the question. If no criteria are visible, "meyar" is null.
        Reply with ONLY this JSON: {"meyar": string|null, "sual": string|null, "cavab": string|null, "cem": number|null, "qeyd": "short note in Azerbaijani, or empty string"}
        """;

    public static string Grade(KsqGradeInput input)
    {
        var no = input.QuestionNo;
        var question = string.IsNullOrWhiteSpace(input.Sual)
            ? $"The question text is printed on the sheet next to number {no}."
            : "Question text: " + input.Sual.Trim();
        var answer = string.IsNullOrWhiteSpace(input.Cavab)
            ? "No model answer was given: first solve the question yourself carefully, then grade."
            : "Correct answer / model solution from the teacher:\n" + input.Cavab.Trim();

        return $$"""
            You are an experienced, fair school teacher in Azerbaijan grading ONE open (written) question of a test (KSQ) from photo(s) of a student's work.
            Question number: {{no}}. Maximum points: {{Num(input.MaxPoints)}}.
            {{question}}
            Assessment criteria (meyar) written by the teacher — points are awarded ONLY according to these criteria.
            Do not give points for anything that is not in these criteria, and do not add new criteria:
            {{input.Meyar.Trim()}}
            {{answer}}
            Instructions:
            - Find the student's handwritten answer to question {{no}} in the photo(s); it may be in Azerbaijani or Russian. Ignore other questions.
            - Grade each criterion of the teacher's list separately, in the same order, one "meyarlar" item per criterion — no extra items. Give partial points only where the criteria allow it. Never exceed a criterion's points or the maximum.
            - Accept correct alternative methods and equivalent forms (another correct formula, equivalent units, reasonable rounding).
            - A blank answer, or text only copied from the question, earns 0.
            - If the student's answer to this question is not visible in the photos at all, set "tapildi": false and "bal": null.
            - Be honest about uncertainty: illegible handwriting or ambiguous work means "eminlik": "aşağı".
            Reply with ONLY this JSON:
            {"tapildi": true|false, "oxunan": "short transcription of the student's answer, max 200 characters", "meyarlar": [{"meyar": "short criterion", "bal": number, "max": number, "izah": "one short sentence in Azerbaijani: why"}], "bal": number|null, "eminlik": "yüksək"|"orta"|"aşağı", "qeyd": "short note in Azerbaijani, or empty string"}
            """;
    }

    public static string Standards(bool hasImages, bool hasText)
    {
        var source = hasImages
            ? "a photo of a school test (KSQ, Azerbaijan)" + (hasText ? " plus the text of its Word file" : string.Empty)
            : "the text of a school test (KSQ, Azerbaijan) Word file";

        return $$"""
            Below is {{source}}.
            Next to each question a curriculum standard code is printed (e.g. "1.1.2", "2.1.1", sometimes "St. 1.2.1" or several codes). The header may also list all standards of the test.
            For every question number, give the standard code(s) written next to THAT question. Do not guess codes that are not printed next to a question.
            Reply with ONLY this JSON: {"suallar":[{"n": number, "standart": string|null}]}
            """;
    }

    public static string ClassResults(int imageCount, int closedCount, int openCount)
    {
        var total = closedCount + openCount;
        var open = openCount == 0
            ? "There are no open questions: \"aciq\" is always []."
            : $"Open (written) questions are numbers {closedCount + 1}–{total}; the teacher writes POINTS for them, not right/wrong. "
              + $"\"aciq\" has exactly {openCount} item(s), in order; null where no points are written.";

        return $$"""
            Below {{(imageCount > 1 ? $"are {imageCount} photos" : "is a photo")}} of a list or table in which a teacher in Azerbaijan recorded the results of a whole class for one test (KSQ). It may be handwritten, printed or a screenshot, in Azerbaijani or Russian.
            The test has {{closedCount}} closed (multiple-choice) questions, numbers 1–{{closedCount}}. {{open}}
            The list may show, for each student, ONE of these:
            - the numbers of the questions answered WRONG (often titled "səhv", "ошибки") → fill "sehv";
            - the numbers of the questions answered CORRECTLY ("düz", "düzgün", "верно") → fill "duz";
            - a grid with + / − (or 1 / 0, ✓ / ✗) under every question number: + is correct, − is wrong, an empty cell or "0" is wrong → fill "sehv";
            - the answer LETTERS A–E the student chose → fill "cavablar", in question order, exactly {{closedCount}} items, null for a blank.
            Decide from the titles and marks which kind it is. If numbers are written next to the names and nothing says whether they are right or wrong, treat them as WRONG and say so in "qeyd".
            Rules:
            - Copy only what is written. Never solve questions, never guess, never invent a student, a number or a point.
            - Expand ranges: "11–14" means 11, 12, 13, 14.
            - "sehv" and "duz" hold only closed question numbers 1–{{closedCount}}.
            - A student for whom it is written that there are no mistakes gets "sehv": []. If only a total score or a COUNT of correct answers is written (no question numbers), "sehv", "duz" and "cavablar" are all null.
            - Every student in the list gets one item, in the same order, with the name copied as written.
            - If a handwritten number could be read in two ways, put your best reading in the list and add to "supheli" {"n": that number, "ola_biler": the other possible number}. If it is unclear without a second reading, "ola_biler" is null.
            Reply with ONLY this JSON:
            {"sinif": string|null, "sagirdler": [{"ad": string|null, "variant": "A"|"B"|null, "sehv": [number]|null, "duz": [number]|null, "cavablar": ["A"|"B"|"C"|"D"|"E"|null]|null, "aciq": [number|null], "supheli": [{"n": number, "ola_biler": number|null}]}], "qeyd": "short note in Azerbaijani, or empty string"}
            """;
    }

    private static string Num(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
