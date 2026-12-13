using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Ai;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;
using MimeduAz.Infrastructure.Persistence;
using MimeduAz.Tests.TestSupport;

namespace MimeduAz.Tests;

/// <summary>AI limitləri: sorğudan əvvəl yoxlama, yalnız uğurun sayılması, aylıq sıfırlanma, ümumi limit, xərc.</summary>
public sealed class AiQuotaServiceTests
{
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly Guid OtherId = Guid.NewGuid();

    /// <summary>15 dekabr 2026, 12:00 Bakı vaxtı.</summary>
    private static readonly DateTimeOffset Noon = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Noon;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Harness(AiQuotaService Sut, AiUsageTracker Tracker, Clock Clock);

    private static Harness Create(
        ApplicationDbContext db, Guid userId, AiLimitsOptions? limits = null, bool isAdmin = false, Clock? clock = null)
    {
        var tracker = new AiUsageTracker();
        clock ??= new Clock();
        var sut = new AiQuotaService(
            db,
            new FakeCurrentUserService(userId, isAdmin),
            tracker,
            Options.Create(limits ?? new AiLimitsOptions()),
            Options.Create(new OpenRouterOptions { VisionModel = "anthropic/claude-haiku-5.5" }),
            clock,
            NullLogger<AiQuotaService>.Instance);
        return new Harness(sut, tracker, clock);
    }

    /// <summary>Uğurlu AI çağırışı: OpenRouter-ə göndərilib, token/xərc qayıdıb.</summary>
    private static Func<Task<string>> Ok(AiUsageTracker tracker, decimal? cost = 0.002m, Action? onCall = null) => () =>
    {
        onCall?.Invoke();
        tracker.MarkSent();
        tracker.Record(new AiCallUsage("anthropic/claude-haiku-5.5", 1200, 300, cost));
        return Task.FromResult("{}");
    };

    [Fact]
    public async Task Card_limit_blocks_before_sending_and_counts_only_successes()
    {
        await using var db = TestHarness.CreateDb();
        var h = Create(db, TeacherId, new AiLimitsOptions { CardsPerMonth = 2 });

        await h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker), CancellationToken.None);

        // Uğursuz sorğu (göndərilib, xəta qayıdıb) xərc qeydinə düşür, amma limitdən getmir.
        var failing = () => h.Sut.RunAsync<string>(AiFeature.Card, 1, () =>
        {
            h.Tracker.MarkSent();
            throw ExternalServiceException.BadGateway("xəta");
        }, CancellationToken.None);
        await failing.Should().ThrowAsync<ExternalServiceException>();

        await h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker), CancellationToken.None);

        var called = false;
        var third = () => h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker, onCall: () => called = true), CancellationToken.None);
        (await third.Should().ThrowAsync<AiQuotaExceededException>())
            .Which.Message.Should().Contain("Bu ayın kart limiti bitdi");
        called.Should().BeFalse("limit bitəndə sorğu AI-a göndərilməməlidir");

        db.AiUsageLogs.Count().Should().Be(3);
        db.AiUsageLogs.Count(l => l.Success).Should().Be(2);

        var quota = await h.Sut.GetMyQuotaAsync(CancellationToken.None);
        var card = quota.Features.Single(f => f.Feature == "card");
        card.Limit.Should().Be(2);
        card.Used.Should().Be(2);
        card.Remaining.Should().Be(0);
        card.Period.Should().Be("month");
    }

    [Fact]
    public async Task Request_not_sent_is_not_logged()
    {
        await using var db = TestHarness.CreateDb();
        var h = Create(db, TeacherId);

        var notConfigured = () => h.Sut.RunAsync<string>(
            AiFeature.KeyExtract, 0, () => throw ExternalServiceException.Unavailable("qurulmayıb"), CancellationToken.None);
        await notConfigured.Should().ThrowAsync<ExternalServiceException>();

        db.AiUsageLogs.Should().BeEmpty();
    }

    [Fact]
    public async Task Monthly_counters_reset_on_the_first_but_total_limits_do_not()
    {
        await using var db = TestHarness.CreateDb();
        var clock = new Clock();
        var h = Create(db, TeacherId, new AiLimitsOptions { CardsPerMonth = 1, OpenGradeTotal = 1 }, clock: clock);

        await h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker), CancellationToken.None);
        await h.Sut.RunAsync(AiFeature.OpenGrade, 1, Ok(h.Tracker), CancellationToken.None);

        // 31 dekabr 23:30 Bakı — hələ dekabrdır.
        clock.Now = new DateTimeOffset(2026, 12, 31, 19, 30, 0, TimeSpan.Zero);
        await FluentActions.Invoking(() => h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker), CancellationToken.None))
            .Should().ThrowAsync<AiQuotaExceededException>();

        // 1 yanvar 00:30 Bakı (31 dekabr 20:30 UTC) — kart sayğacı sıfırlanır, açıq sual yox.
        clock.Now = new DateTimeOffset(2026, 12, 31, 20, 30, 0, TimeSpan.Zero);
        await h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker), CancellationToken.None);
        var openGrade = () => h.Sut.RunAsync(AiFeature.OpenGrade, 1, Ok(h.Tracker), CancellationToken.None);
        (await openGrade.Should().ThrowAsync<AiQuotaExceededException>())
            .Which.Message.Should().Contain("Pulsuz yoxlamalarınız bitdi");

        var quota = await h.Sut.GetMyQuotaAsync(CancellationToken.None);
        quota.Features.Single(f => f.Feature == "card").ResetsAt
            .Should().Be(new DateTime(2027, 1, 31, 20, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Global_daily_limit_stops_everyone_including_admin()
    {
        await using var db = TestHarness.CreateDb();
        var limits = new AiLimitsOptions { GlobalDailyRequests = 2 };
        var teacher = Create(db, TeacherId, limits);
        var other = Create(db, OtherId, limits);
        var admin = Create(db, Guid.NewGuid(), limits, isAdmin: true);

        await teacher.Sut.RunAsync(AiFeature.Card, 1, Ok(teacher.Tracker), CancellationToken.None);
        await other.Sut.RunAsync(AiFeature.Card, 1, Ok(other.Tracker), CancellationToken.None);

        (await FluentActions.Invoking(() => admin.Sut.RunAsync(AiFeature.Syllabus, 0, Ok(admin.Tracker), CancellationToken.None))
            .Should().ThrowAsync<AiQuotaExceededException>())
            .Which.Message.Should().Contain("müvəqqəti dayandırılıb");

        (await teacher.Sut.GetMyQuotaAsync(CancellationToken.None)).GlobalPaused.Should().BeTrue();

        var summary = await admin.Sut.GetSummaryAsync(CancellationToken.None);
        summary.GlobalPausedToday.Should().BeTrue();
        summary.GlobalPausedAt.Should().NotBeNull();
        summary.TodayRequests.Should().Be(2);
    }

    [Fact]
    public async Task Admin_is_not_limited_per_teacher()
    {
        await using var db = TestHarness.CreateDb();
        var admin = Create(db, TeacherId, new AiLimitsOptions { SolveTotal = 0 }, isAdmin: true);

        await admin.Sut.RunAsync(AiFeature.Solve, 1, Ok(admin.Tracker), CancellationToken.None);

        (await admin.Sut.GetMyQuotaAsync(CancellationToken.None)).Unlimited.Should().BeTrue();
    }

    [Fact]
    public async Task Grants_raise_limits_monthly_grant_only_for_current_month()
    {
        await using var db = TestHarness.CreateDb();
        db.Users.Add(new ApplicationUser { Id = TeacherId, Email = "muellim@mimedu.az", NormalizedEmail = "MUELLIM@MIMEDU.AZ", FullName = "Müəllim" });
        await db.SaveChangesAsync();

        var clock = new Clock();
        var limits = new AiLimitsOptions { OpenGradeTotal = 1, CardsPerMonth = 1 };
        var teacher = Create(db, TeacherId, limits, clock: clock);
        var admin = Create(db, Guid.NewGuid(), limits, isAdmin: true, clock: clock);

        await teacher.Sut.RunAsync(AiFeature.OpenGrade, 1, Ok(teacher.Tracker), CancellationToken.None);
        await teacher.Sut.RunAsync(AiFeature.Card, 1, Ok(teacher.Tracker), CancellationToken.None);

        var after = await admin.Sut.GrantAsync(
            new GrantAiQuotaRequest { Email = "Muellim@mimedu.az", Feature = "openGrade", Amount = 100, Note = "ödəniş" },
            CancellationToken.None);
        after.Features.Single(f => f.Feature == "openGrade").Remaining.Should().Be(100);

        await admin.Sut.GrantAsync(
            new GrantAiQuotaRequest { Email = "muellim@mimedu.az", Feature = "card", Amount = 5 }, CancellationToken.None);

        await teacher.Sut.RunAsync(AiFeature.OpenGrade, 1, Ok(teacher.Tracker), CancellationToken.None);
        (await teacher.Sut.GetMyQuotaAsync(CancellationToken.None)).Features.Single(f => f.Feature == "card").Remaining.Should().Be(5);

        // Növbəti ay: aylıq əlavə bitir, ümumi əlavə qalır.
        clock.Now = Noon.AddMonths(1);
        var quota = await teacher.Sut.GetMyQuotaAsync(CancellationToken.None);
        quota.Features.Single(f => f.Feature == "card").Limit.Should().Be(1);
        quota.Features.Single(f => f.Feature == "openGrade").Remaining.Should().Be(99);

        await admin.Sut.Invoking(s => s.GrantAsync(
                new GrantAiQuotaRequest { Email = "yoxdur@mimedu.az", Feature = "card", Amount = 1 }, CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        await admin.Sut.Invoking(s => s.GrantAsync(
                new GrantAiQuotaRequest { Email = "muellim@mimedu.az", Feature = "syllabus", Amount = 1 }, CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();
    }

    [Fact]
    public async Task Cost_is_taken_from_openrouter_or_estimated_from_tokens()
    {
        await using var db = TestHarness.CreateDb();
        db.Users.Add(new ApplicationUser { Id = TeacherId, Email = "t@mimedu.az", FullName = "Test Müəllim" });
        await db.SaveChangesAsync();
        var h = Create(db, TeacherId, new AiLimitsOptions { InputPricePerMillionTokens = 1m, OutputPricePerMillionTokens = 5m });

        await h.Sut.RunAsync(AiFeature.Card, 1, Ok(h.Tracker, cost: 0.0031m), CancellationToken.None);
        await h.Sut.RunAsync(AiFeature.Criteria, 2, Ok(h.Tracker, cost: null), CancellationToken.None);

        var logs = db.AiUsageLogs.OrderBy(l => l.Feature).ToList();
        logs[0].CostUsd.Should().Be(0.0031m);
        logs[0].CostEstimated.Should().BeFalse();
        logs[1].CostUsd.Should().Be(0.0027m); // 1200 × 1$ + 300 × 5$ per 1M
        logs[1].CostEstimated.Should().BeTrue();
        logs[1].Images.Should().Be(2);
        logs[1].Model.Should().Be("anthropic/claude-haiku-5.5");

        var summary = await h.Sut.GetSummaryAsync(CancellationToken.None);
        summary.Totals.Single(t => t.Period == "today").CostUsd.Should().Be(0.0058m);
        summary.Totals.Single(t => t.Period == "month").Requests.Should().Be(2);
        var row = summary.Teachers.Single();
        row.FullName.Should().Be("Test Müəllim");
        row.RequestsThisMonth.Should().Be(2);
        row.Quotas.Single(q => q.Feature == "criteria").Used.Should().Be(1);
        summary.Recent.Should().HaveCount(2);
    }
}
