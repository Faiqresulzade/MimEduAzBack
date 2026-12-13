using FluentAssertions;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Services;
using MimeduAz.Tests.TestSupport;

namespace MimeduAz.Tests;

/// <summary>Təlimin adı, təsviri və posterinə görə AI proqram təklifi.</summary>
public sealed class TrainingSyllabusAiTests
{
    [Fact]
    public async Task Sends_training_details_and_poster_and_returns_clean_items()
    {
        var client = new FakeClient("""
            {"items":["Terapevtik psixoloji seans.","  KSQ yoxlama alətinin təqdimatı ","", 5, "Sual-cavab"],"qeyd":""}
            """);
        var sut = new TrainingSyllabusAiService(client, new PassThroughAiQuota());
        var poster = new TrainingPosterImage(new MemoryStream(new byte[] { 1, 2, 3 }), "image/png", 3);

        var result = await sut.SuggestAsync(
            new TrainingSyllabusInput("Müəllimlər üçün praktik-psixoloji təlim", "Klinik psixoloq ilə seans və KSQ aləti", "Live", "1", 2),
            poster,
            CancellationToken.None);

        result.Items.Should().Equal("Terapevtik psixoloji seans", "KSQ yoxlama alətinin təqdimatı", "Sual-cavab");
        result.Qeyd.Should().BeNull();
        client.Images.Should().Be(1);
        client.Prompt.Should().Contain("Müəllimlər üçün praktik-psixoloji təlim")
            .And.Contain("Klinik psixoloq")
            .And.Contain("poster is attached")
            .And.Contain("Never put dates");
    }

    [Fact]
    public async Task Works_without_poster()
    {
        var client = new FakeClient("""{"items":["Bir"],"qeyd":"Məlumat azdır"}""");
        var result = await new TrainingSyllabusAiService(client, new PassThroughAiQuota()).SuggestAsync(
            new TrainingSyllabusInput("Word və süni intellekt", "Sənədləri tez tənzimləmək", null, null, null), null, CancellationToken.None);

        result.Items.Should().Equal("Bir");
        result.Qeyd.Should().Be("Məlumat azdır");
        client.Images.Should().Be(0);
        client.Prompt.Should().Contain("No poster is attached");
    }

    [Fact]
    public async Task Rejects_empty_input_and_bad_poster()
    {
        var sut = new TrainingSyllabusAiService(new FakeClient("{}"), new PassThroughAiQuota());

        await sut.Invoking(s => s.SuggestAsync(new TrainingSyllabusInput("", "", null, null, null), null, CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();

        var pdf = new TrainingPosterImage(new MemoryStream(new byte[] { 1 }), "application/pdf", 1);
        await sut.Invoking(s => s.SuggestAsync(new TrainingSyllabusInput("Ad kifayətdir", "", null, null, null), pdf, CancellationToken.None))
            .Should().ThrowAsync<ValidationFailedException>();
    }

    [Fact]
    public void Parse_caps_items_and_survives_bad_json()
    {
        var many = "{\"items\":[" + string.Join(",", Enumerable.Range(1, 20).Select(i => $"\"Mövzu {i}\"")) + "]}";
        TrainingSyllabusAiService.Parse(many).Items.Should().HaveCount(TrainingSyllabusAiService.MaxItems);
        TrainingSyllabusAiService.Parse("{\"items\":\"x\"}").Items.Should().BeEmpty();
    }

    private sealed class FakeClient : IKsqAiClient
    {
        private readonly string _json;
        public FakeClient(string json) => _json = json;
        public string Prompt { get; private set; } = string.Empty;
        public int Images { get; private set; }

        public Task<string> CompleteJsonAsync(
            string prompt, IReadOnlyList<KsqAiImage> images, int maxTokens, int timeoutSeconds, CancellationToken ct)
        {
            Prompt = prompt;
            Images = images.Count;
            return Task.FromResult(_json);
        }
    }
}
