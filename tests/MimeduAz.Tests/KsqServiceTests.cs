using FluentAssertions;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Application.Services;
using MimeduAz.Application.Validators;
using MimeduAz.Contracts.Ksq;
using MimeduAz.Infrastructure.Ai;
using MimeduAz.Infrastructure.Persistence;
using MimeduAz.Tests.TestSupport;

namespace MimeduAz.Tests;

public sealed class KsqServiceTests
{
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly Guid OtherTeacherId = Guid.NewGuid();

    // "15 sual (14+1)" preseti
    private static readonly int[] Closed15 = { 4, 4, 4, 4, 4, 6, 6, 6, 6, 6, 7, 7, 8, 8 };
    private static readonly int[] Open15 = { 20 };

    // ------------------------------------------------------------ Bal hesablanması

    [Fact]
    public void Compute_adds_points_of_correct_answers_and_lists_wrong_and_blank_questions()
    {
        var key = new string?[] { "A", "B", "C", "D" };
        var answers = new string?[] { "A", "C", null, "D" };

        var score = KsqScoring.Compute(new[] { 2, 3, 5, 7 }, new[] { 10 }, key, answers, new decimal?[] { 4 });

        score.Bal.Should().Be(2 + 7 + 4);
        score.Max.Should().Be(27);
        score.Sehv.Should().Equal(2, 3);
    }

    [Fact]
    public void Compute_clamps_open_scores_between_zero_and_question_max()
    {
        var score = KsqScoring.Compute(
            new[] { 1 }, new[] { 10, 10 }, new string?[] { "A" }, new string?[] { "B" }, new decimal?[] { 15, -3 });

        score.Bal.Should().Be(10);
    }

    [Theory]
    [InlineData("a", "A")]
    [InlineData(" E ", "E")]
    [InlineData("C)", "C")]
    [InlineData("F", null)]
    [InlineData("AB", null)]
    [InlineData("", null)]
    public void NormalizeLetter_accepts_only_single_A_to_E(string input, string? expected) =>
        KsqScoring.NormalizeLetter(input).Should().Be(expected);

    // ------------------------------------------------------------ Validasiya (preset və Sərbəst)

    [Fact]
    public void Validator_accepts_custom_format_25_closed_and_3_open()
    {
        var request = new SaveKsqTestRequest
        {
            Name = "Sərbəst",
            ClosedPoints = Enumerable.Range(0, 25).Select(i => i % 5 + 1).ToList(),
            OpenPoints = new List<int> { 5, 10, 0 },
            KeyA = Enumerable.Repeat<string?>(null, 25).ToList(),
            KeyB = Enumerable.Repeat<string?>("C", 25).ToList()
        };

        new SaveKsqTestRequestValidator().Validate(request).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 1, 100, 0)]   // 0 qapalı sual
    [InlineData(61, 0, 1, 61)]   // 60-dan çox
    [InlineData(5, 11, 1, 5)]    // 10-dan çox açıq sual
    [InlineData(5, 1, 101, 5)]   // bal > 100
    [InlineData(5, 1, -1, 5)]    // mənfi bal
    [InlineData(5, 1, 10, 4)]    // açar qısadır
    [InlineData(5, 1, 10, 6)]    // açar uzundur
    public void Validator_rejects_out_of_range_counts_points_and_key_lengths(
        int closed, int open, int points, int keyLength)
    {
        var request = new SaveKsqTestRequest
        {
            Name = "Test",
            ClosedPoints = Enumerable.Repeat(points, closed).ToList(),
            OpenPoints = Enumerable.Repeat(Math.Clamp(points, 0, 100), open).ToList(),
            KeyA = Enumerable.Repeat<string?>(null, keyLength).ToList(),
            KeyB = Enumerable.Repeat<string?>(null, keyLength).ToList()
        };

        new SaveKsqTestRequestValidator().Validate(request).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Custom_format_scores_with_its_own_counts_and_points()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var closed = Enumerable.Range(0, 25).Select(i => i % 5 + 1).ToList(); // 1..5 təkrarlanır, cəmi 75
        var test = await sut.CreateTestAsync(new SaveKsqTestRequest
        {
            Name = "Sərbəst 25+3",
            ClosedPoints = closed,
            OpenPoints = new List<int> { 5, 10, 10 },
            KeyA = Enumerable.Repeat<string?>("B", 25).ToList(),
            KeyB = Enumerable.Repeat<string?>(null, 25).ToList()
        }, CancellationToken.None);

        var answers = Enumerable.Repeat<string?>("B", 25).ToList();
        answers[24] = "A"; // 25-ci sual (5 bal) səhv

        var result = await sut.SaveResultAsync(new SaveKsqResultRequest
        {
            TestId = test.Id, Variant = "A", Cavablar = answers, Aciq = new List<decimal?> { 5, 7.5m, null }
        }, CancellationToken.None);

        result.Max.Should().Be(75 + 25);
        result.Bal.Should().Be(75 - 5 + 5 + 7.5m);
        result.Sehv.Should().Equal(25);
        result.Cavablar.Should().HaveCount(25);
        result.Aciq.Should().Equal(5m, 7.5m, 0m);
    }

    // ------------------------------------------------------------ Testlər

    [Fact]
    public async Task Tests_are_visible_only_to_their_owner()
    {
        await using var db = TestHarness.CreateDb();
        await CreateSut(db, TeacherId).CreateTestAsync(Request("Riyaziyyat KSQ-1"), CancellationToken.None);

        var mine = await CreateSut(db, TeacherId).GetTestsAsync(CancellationToken.None);
        var theirs = await CreateSut(db, OtherTeacherId).GetTestsAsync(CancellationToken.None);

        mine.Should().ContainSingle(t => t.Name == "Riyaziyyat KSQ-1");
        theirs.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_normalizes_keys_to_closed_question_count()
    {
        await using var db = TestHarness.CreateDb();
        var request = Request("Test");
        request.KeyA = new List<string?> { "a", "b" };
        request.KeyB = new List<string?>();

        var test = await CreateSut(db, TeacherId).CreateTestAsync(request, CancellationToken.None);

        test.KeyA.Should().HaveCount(Closed15.Length);
        test.KeyA.Take(2).Should().Equal("A", "B");
        test.KeyA.Skip(2).Should().OnlyContain(k => k == null);
        test.KeyB.Should().HaveCount(Closed15.Length);
    }

    [Fact]
    public async Task Other_teacher_cannot_update_or_delete_test()
    {
        await using var db = TestHarness.CreateDb();
        var test = await CreateSut(db, TeacherId).CreateTestAsync(Request("Test"), CancellationToken.None);
        var other = CreateSut(db, OtherTeacherId);

        var update = () => other.UpdateTestAsync(test.Id, Request("Oğurlandı"), CancellationToken.None);
        var delete = () => other.DeleteTestAsync(test.Id, CancellationToken.None);

        await update.Should().ThrowAsync<NotFoundException>();
        await delete.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Deleting_test_deletes_its_results()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var test = await sut.CreateTestAsync(ReadyRequest("Test"), CancellationToken.None);
        await sut.SaveResultAsync(Result(test.Id, "9A"), CancellationToken.None);

        await sut.DeleteTestAsync(test.Id, CancellationToken.None);

        db.KsqTests.Should().BeEmpty();
        db.KsqResults.Should().BeEmpty();
    }

    // ------------------------------------------------------------ Nəticələr

    [Fact]
    public async Task SaveResult_recomputes_score_on_server()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var test = await sut.CreateTestAsync(ReadyRequest("Test"), CancellationToken.None);

        // Bütün cavablar "A" (açar), 1-ci və 14-cü sual səhv, açıq sualda 25 (max 20-yə kəsilir).
        var request = Result(test.Id, "9A");
        request.Cavablar[0] = "B";
        request.Cavablar[13] = null;
        request.Aciq = new List<decimal?> { 25 };

        var result = await sut.SaveResultAsync(request, CancellationToken.None);

        result.Max.Should().Be(Closed15.Sum() + 20);
        result.Bal.Should().Be(Closed15.Sum() - 4 - 8 + 20);
        result.Sehv.Should().Equal(1, 14);
        result.Aciq.Should().Equal(20m);
        result.Test.Should().Be("Test");
    }

    [Fact]
    public async Task SaveResult_rejects_variant_whose_key_is_not_ready()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var request = ReadyRequest("Test");
        request.KeyB = new List<string?> { "A" };
        var test = await sut.CreateTestAsync(request, CancellationToken.None);

        var result = Result(test.Id, "9A");
        result.Variant = "B";

        var act = () => sut.SaveResultAsync(result, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*B variantının açarı hazır deyil*");
    }

    [Fact]
    public async Task Bulk_save_is_all_or_nothing()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var test = await sut.CreateTestAsync(ReadyRequest("Test"), CancellationToken.None);

        var bad = Result(test.Id, "9A");
        bad.Variant = "B"; // B açarı boşdur

        var act = () => sut.SaveResultsAsync(
            new SaveKsqResultsBulkRequest { Items = { Result(test.Id, "9A"), bad } }, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
        db.KsqResults.Should().BeEmpty();
    }

    [Fact]
    public async Task GetResults_filters_by_test_and_class_and_returns_classes_of_test()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var first = await sut.CreateTestAsync(ReadyRequest("Birinci"), CancellationToken.None);
        var second = await sut.CreateTestAsync(ReadyRequest("İkinci"), CancellationToken.None);

        await sut.SaveResultsAsync(new SaveKsqResultsBulkRequest
        {
            Items = { Result(first.Id, "9A"), Result(first.Id, "9B"), Result(second.Id, "10A") }
        }, CancellationToken.None);

        var filtered = await sut.GetResultsAsync(first.Id, "9B", CancellationToken.None);
        var otherTeacher = await CreateSut(db, OtherTeacherId).GetResultsAsync(null, null, CancellationToken.None);

        filtered.Items.Should().ContainSingle(r => r.Sinif == "9B");
        filtered.Classes.Should().Equal("9A", "9B");
        otherTeacher.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Other_teacher_cannot_delete_result()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var test = await sut.CreateTestAsync(ReadyRequest("Test"), CancellationToken.None);
        var saved = await sut.SaveResultAsync(Result(test.Id, "9A"), CancellationToken.None);

        var act = () => CreateSut(db, OtherTeacherId).DeleteResultAsync(saved.Id, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        db.KsqResults.Should().ContainSingle();
    }

    // ------------------------------------------------------------ Şəkil oxuma

    [Fact]
    public async Task Scan_rejects_unsupported_image_type_before_calling_ai()
    {
        await using var db = TestHarness.CreateDb();
        var reader = new FakeCardReader();
        var sut = CreateSut(db, TeacherId, reader);

        var act = () => sut.ScanAsync(new MemoryStream(new byte[10]), "application/pdf", 10, 14, 1, CancellationToken.None);

        await act.Should().ThrowAsync<ValidationFailedException>();
        reader.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Scan_stops_after_per_minute_limit()
    {
        await using var db = TestHarness.CreateDb();
        var reader = new FakeCardReader();
        var limiter = new KsqScanRateLimiter(
            Options.Create(new KsqOptions { ScansPerMinute = 2, ScansPerDay = 100 }), TimeProvider.System);
        var sut = CreateSut(db, TeacherId, reader, limiter);

        Task<KsqScanResultDto> Scan() =>
            sut.ScanAsync(new MemoryStream(new byte[10]), "image/jpeg", 10, 14, 1, CancellationToken.None);

        await Scan();
        await Scan();
        var third = () => Scan();

        await third.Should().ThrowAsync<TooManyRequestsException>();
        reader.Calls.Should().Be(2);
    }

    [Fact]
    public void RateLimiter_daily_limit_resets_after_a_day()
    {
        var clock = new ManualClock(DateTimeOffset.Parse("2026-10-28T08:00:00Z"));
        var limiter = new KsqScanRateLimiter(
            Options.Create(new KsqOptions { ScansPerMinute = 100, ScansPerDay = 2 }), clock);

        limiter.Acquire(TeacherId);
        limiter.Acquire(TeacherId);
        var blocked = () => limiter.Acquire(TeacherId);
        blocked.Should().Throw<TooManyRequestsException>().WithMessage("*Sutkalıq*");

        clock.Now = clock.Now.AddDays(1).AddSeconds(1);
        limiter.Acquire(TeacherId);
    }

    // ------------------------------------------------------------ AI cavabının parse-ı

    [Fact]
    public void Parser_reads_fenced_json_and_normalizes_arrays()
    {
        const string content = """
            Budur:
            ```json
            {"ad":" Əli Məmmədov ","variant":"b","kod":"1234","cavablar":["a","B","X",null],"aciq":["12"],"unsure":[3, "4", 99],"qeyd":null}
            ```
            """;

        var result = KsqCardResponseParser.TryParse(content, closedCount: 5, openCount: 2);

        result.Should().NotBeNull();
        result!.Ad.Should().Be("Əli Məmmədov");
        result.Variant.Should().Be("B");
        result.Kod.Should().Be("1234");
        result.Cavablar.Should().Equal("A", "B", null, null, null);
        // Açıq sual — müəllimin yazdığı bal; köhnə mətn sahəsi boşdur.
        result.AciqBal.Should().Equal(12m, null);
        result.AciqCavablar.Should().Equal(null, null);
        // "X" (iki işarə), null (görünmür) və çatışmayan sətir şübhəlidir.
        result.Unsure.Should().Equal(3, 4, 5);
        result.Bos.Should().BeEmpty();
        result.Qeyd.Should().BeNull();
    }

    [Fact]
    public void Parser_marks_dash_as_blank_not_unsure()
    {
        const string content = """
            {"ad":null,"variant":null,"kod":null,"cavablar":["A","-","boş","X"],"aciq":["7,5"],"eminlik":"yüksək","qeyd":""}
            """;

        var result = KsqCardResponseParser.TryParse(content, closedCount: 4, openCount: 1)!;

        result.Cavablar.Should().Equal("A", null, null, null);
        result.Bos.Should().Equal(2, 3);
        result.Unsure.Should().Equal(4);
        result.AciqBal.Should().Equal(7.5m);
        result.Eminlik.Should().Be("yüksək");
    }

    [Theory]
    [InlineData("```json\n{\"a\":1}\n```", "{\"a\":1}")]
    [InlineData("Cavab: {\"variantlar\":[]} son", "{\"variantlar\":[]}")]
    [InlineData("[1,2]", null)]
    [InlineData("{ json deyil }", null)]
    [InlineData(null, null)]
    public void Ai_client_extracts_only_valid_json_objects(string? content, string? expected) =>
        OpenRouterKsqAiClient.ExtractJsonObject(content).Should().Be(expected);

    // ------------------------------------------------------------ Standartlar, meyar, profil

    [Fact]
    public async Task Test_keeps_standards_and_open_questions_when_old_client_omits_them()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);

        var request = ReadyRequest("KSQ-1");
        request.ClosedStandards = Enumerable.Range(1, Closed15.Length).Select(i => (string?)$"1.{i}").ToList();
        request.OpenStandards = new List<string?> { "2.1.1" };
        request.OpenQuestions = new List<KsqOpenQuestionDto> { new() { Meyar = "1) Tənlik — 20 bal", Sual = "Həll edin" } };
        request.Fenn = "Kimya";
        request.KsqNo = "2";
        var created = await sut.CreateTestAsync(request, CancellationToken.None);

        // Köhnə mobil versiya yeni sahələri göndərmir.
        var updated = await sut.UpdateTestAsync(created.Id, ReadyRequest("KSQ-1 yeni"), CancellationToken.None);

        updated.Name.Should().Be("KSQ-1 yeni");
        updated.ClosedStandards.Should().HaveCount(Closed15.Length).And.StartWith("1.1");
        updated.OpenStandards.Should().Equal("2.1.1");
        updated.OpenQuestions.Single().Meyar.Should().Be("1) Tənlik — 20 bal");
        updated.Fenn.Should().Be("Kimya");
        updated.KsqNo.Should().Be("2");
    }

    [Fact]
    public async Task Test_lists_are_padded_to_question_count_for_old_tests()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);

        var created = await sut.CreateTestAsync(ReadyRequest("Köhnə"), CancellationToken.None);

        created.ClosedStandards.Should().HaveCount(Closed15.Length).And.OnlyContain(s => s == string.Empty);
        created.OpenQuestions.Should().HaveCount(Open15.Length);
        created.OpenQuestions[0].Meyar.Should().BeEmpty();
    }

    [Fact]
    public async Task AssignClass_updates_only_results_without_class_of_that_test()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);
        var test = await sut.CreateTestAsync(ReadyRequest("T"), CancellationToken.None);
        var other = await sut.CreateTestAsync(ReadyRequest("Başqa"), CancellationToken.None);

        await sut.SaveResultAsync(Result(test.Id, ""), CancellationToken.None);
        await sut.SaveResultAsync(Result(test.Id, ""), CancellationToken.None);
        await sut.SaveResultAsync(Result(test.Id, "9A"), CancellationToken.None);
        await sut.SaveResultAsync(Result(other.Id, ""), CancellationToken.None);

        var assigned = await sut.AssignClassAsync(new AssignKsqClassRequest { TestId = test.Id, Sinif = " 9B " }, CancellationToken.None);

        assigned.Updated.Should().Be(2);
        var list = await sut.GetResultsAsync(test.Id, null, CancellationToken.None);
        list.Items.Select(r => r.Sinif).Should().BeEquivalentTo(new[] { "9B", "9B", "9A" });
        (await sut.GetResultsAsync(other.Id, null, CancellationToken.None)).Items.Single().Sinif.Should().BeEmpty();
    }

    [Fact]
    public async Task Profile_is_saved_per_teacher()
    {
        await using var db = TestHarness.CreateDb();
        var sut = CreateSut(db, TeacherId);

        (await sut.GetProfileAsync(CancellationToken.None)).School.Should().BeEmpty();

        await sut.SaveProfileAsync(new SaveKsqProfileRequest
        {
            School = " 215 nömrəli məktəb ",
            Teacher = "Vəfa Kərimli",
            ClassSizes = new List<KsqClassSizeDto> { new() { Sinif = "9A", Count = 25 }, new() { Sinif = "", Count = 3 } }
        }, CancellationToken.None);

        var profile = await sut.GetProfileAsync(CancellationToken.None);
        profile.School.Should().Be("215 nömrəli məktəb");
        profile.ClassSizes.Should().ContainSingle(c => c.Sinif == "9A" && c.Count == 25);

        (await CreateSut(db, OtherTeacherId).GetProfileAsync(CancellationToken.None)).Teacher.Should().BeEmpty();
    }

    // ------------------------------------------------------------ AI köməkçiləri

    [Fact]
    public async Task Ai_solve_sends_solve_prompt_with_docx_text_and_counts_toward_limit()
    {
        var client = new FakeAiClient();
        var limiter = new KsqScanRateLimiter(
            Options.Create(new KsqOptions { ScansPerMinute = 1, ScansPerDay = 100 }), TimeProvider.System);
        var sut = new KsqAiService(client, new FakeCurrentUserService(TeacherId), limiter, Options.Create(new KsqOptions()), new PassThroughAiQuota(), Options.Create(new AiLimitsOptions()));

        var json = await sut.ExtractKeyAsync("solve", Array.Empty<KsqUpload>(), "1. H2O nədir? A) su", CancellationToken.None);

        json.Should().Be("{}");
        client.LastPrompt.Should().Contain("you must SOLVE it").And.Contain("H2O nədir?");
        client.LastImages.Should().Be(0);

        var again = () => sut.ExtractKeyAsync("extract", Array.Empty<KsqUpload>(), "mətn", CancellationToken.None);
        await again.Should().ThrowAsync<TooManyRequestsException>();
    }

    [Fact]
    public async Task Ai_rejects_bad_input()
    {
        var sut = new KsqAiService(new FakeAiClient(), new FakeCurrentUserService(TeacherId),
            new KsqScanRateLimiter(Options.Create(new KsqOptions()), TimeProvider.System), Options.Create(new KsqOptions()),
            new PassThroughAiQuota(), Options.Create(new AiLimitsOptions()));

        await sut.Invoking(s => s.ExtractKeyAsync("guess", Array.Empty<KsqUpload>(), "x", CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();
        await sut.Invoking(s => s.ExtractKeyAsync("extract", Array.Empty<KsqUpload>(), null, CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();
        await sut.Invoking(s => s.ReadCriteriaAsync(Array.Empty<KsqUpload>(), 15, 20, CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();

        var pdf = new KsqUpload(new MemoryStream(new byte[] { 1 }), "application/pdf", 1);
        await sut.Invoking(s => s.GradeOpenAsync(new[] { pdf }, new KsqGradeInput(15, 20, null, "1) x — 20 bal", null), CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();
        await sut.Invoking(s => s.GradeOpenAsync(new[] { Png() }, new KsqGradeInput(15, 20, null, " ", null), CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();
    }

    [Fact]
    public async Task Ai_grade_prompt_contains_criteria_and_model_answer()
    {
        var client = new FakeAiClient();
        var sut = new KsqAiService(client, new FakeCurrentUserService(TeacherId),
            new KsqScanRateLimiter(Options.Create(new KsqOptions()), TimeProvider.System), Options.Create(new KsqOptions()),
            new PassThroughAiQuota(), Options.Create(new AiLimitsOptions()));

        await sut.GradeOpenAsync(new[] { Png(), Png() },
            new KsqGradeInput(15, 20, "Kütləni tapın", "1) Tənlik — 6 bal\n2) Hesablama — 14 bal", "m = 4 q"), CancellationToken.None);

        client.LastImages.Should().Be(2);
        client.LastPrompt.Should().Contain("Question number: 15. Maximum points: 20.")
            .And.Contain("1) Tənlik — 6 bal")
            .And.Contain("m = 4 q")
            .And.Contain("Kütləni tapın");
    }

    private static KsqUpload Png() => new(new MemoryStream(new byte[] { 137, 80, 78, 71 }), "image/png", 4);

    private sealed class FakeAiClient : IKsqAiClient
    {
        public string LastPrompt { get; private set; } = string.Empty;
        public int LastImages { get; private set; }

        public Task<string> CompleteJsonAsync(
            string prompt, IReadOnlyList<KsqAiImage> images, int maxTokens, int timeoutSeconds, CancellationToken ct)
        {
            LastPrompt = prompt;
            LastImages = images.Count;
            return Task.FromResult("{}");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bağışlayın, oxuya bilmədim.")]
    [InlineData("{ bu json deyil }")]
    public void Parser_returns_null_for_unreadable_content(string? content) =>
        KsqCardResponseParser.TryParse(content, 14, 1).Should().BeNull();

    // ------------------------------------------------------------ Köməkçilər

    private static KsqService CreateSut(
        ApplicationDbContext db,
        Guid userId,
        IKsqCardReader? reader = null,
        IKsqScanRateLimiter? limiter = null) =>
        new(
            db,
            new FakeCurrentUserService(userId),
            reader ?? new FakeCardReader(),
            limiter ?? new KsqScanRateLimiter(Options.Create(new KsqOptions()), TimeProvider.System),
            Options.Create(new KsqOptions()),
            new PassThroughAiQuota());

    private static SaveKsqTestRequest Request(string name) => new()
    {
        Name = name,
        ClosedPoints = Closed15.ToList(),
        OpenPoints = Open15.ToList()
    };

    /// <summary>A variantının bütün cavabları "A"; B boşdur.</summary>
    private static SaveKsqTestRequest ReadyRequest(string name)
    {
        var request = Request(name);
        request.KeyA = Enumerable.Repeat<string?>("A", Closed15.Length).ToList();
        return request;
    }

    private static SaveKsqResultRequest Result(Guid testId, string sinif) => new()
    {
        TestId = testId,
        Sinif = sinif,
        Ad = "Şagird",
        Variant = "A",
        Cavablar = Enumerable.Repeat<string?>("A", Closed15.Length).ToList(),
        Aciq = new List<decimal?> { 0 }
    };

    private sealed class FakeCardReader : IKsqCardReader
    {
        public int Calls { get; private set; }

        public Task<KsqScanResultDto> ReadAsync(
            byte[] image, string contentType, int closedCount, int openCount, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new KsqScanResultDto(
                "Şagird", "A", null,
                Enumerable.Repeat<string?>("A", closedCount).ToList(),
                Enumerable.Repeat<string?>(null, openCount).ToList(),
                Array.Empty<int>(), null));
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        public ManualClock(DateTimeOffset now) => Now = now;

        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
