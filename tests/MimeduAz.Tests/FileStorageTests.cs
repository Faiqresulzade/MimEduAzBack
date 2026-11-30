using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Services;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;
using MimeduAz.Infrastructure.Storage;
using MimeduAz.Tests.TestSupport;

namespace MimeduAz.Tests;

/// <summary>Faylların daimi saxlanması (Supabase Storage) və moderator üçün faylın açılması.</summary>
public sealed class FileStorageTests
{
    [Theory]
    [InlineData("8-ci Sinif Kimya KSQ-1.pdf", "8-ci_Sinif_Kimya_KSQ-1.pdf")]
    [InlineData("Ai ilə zəfər hekayəsi (2).docx", "Ai_ile_zefer_hekayesi_2.docx")]
    [InlineData("Şəkil Çəkmə Ğ Ö Ü İ ı.PNG", "Shekil_Chekme_G_O_U_I_i.png")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("???.pdf", "fayl.pdf")]
    public void Stored_names_are_ascii_and_keep_the_extension(string input, string expected)
    {
        StorageKeys.SafeName(input).Should().Be(expected);
    }

    [Fact]
    public void Keys_live_in_the_folder_with_a_unique_prefix()
    {
        var key = StorageKeys.Build("/uploads/resources/", "Test.pdf");

        key.Should().MatchRegex("^uploads/resources/[0-9a-f-]{36}-Test\\.pdf$");
    }

    [Theory]
    [InlineData("uploads/../appsettings.json")]
    [InlineData("")]
    public void Path_traversal_is_rejected(string path)
    {
        var act = () => StorageKeys.Normalize(path);

        act.Should().Throw<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Supabase_storage_uploads_reads_and_deletes_through_the_rest_api()
    {
        var handler = new FakeSupabase();
        var sut = CreateSupabase(handler);

        var key = await sut.SaveAsync(
            new MemoryStream(Encoding.UTF8.GetBytes("pdf-məzmun")), "Kimya ə.pdf", CancellationToken.None);

        key.Should().StartWith("uploads/resources/").And.EndWith("-Kimya_e.pdf");
        handler.Requests.Should().ContainSingle(r => r.Method == HttpMethod.Post
            && r.Url == $"https://x.supabase.co/storage/v1/object/mimedu-files/{key}"
            && r.ContentType == "application/pdf");

        await using (var stream = await sut.GetAsync("/" + key, CancellationToken.None))
        {
            (await new StreamReader(stream).ReadToEndAsync()).Should().Be("pdf-məzmun");
        }

        sut.GetPublicUrl(key).Should().Be("/" + key);

        await sut.DeleteAsync(key, CancellationToken.None);
        handler.Objects.Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_supabase_object_is_reported_as_file_not_found()
    {
        var sut = CreateSupabase(new FakeSupabase());

        var act = () => sut.GetAsync("uploads/resources/yoxdur.pdf", CancellationToken.None);

        await act.Should().ThrowAsync<FileNotFoundException>();
    }

    [Fact]
    public async Task Private_bucket_is_created_when_missing()
    {
        var handler = new FakeSupabase();

        await CreateSupabase(handler).EnsureBucketAsync(CancellationToken.None);

        handler.Requests.Should().Contain(r => r.Method == HttpMethod.Post
            && r.Url == "https://x.supabase.co/storage/v1/bucket"
            && r.Body!.Contains("\"public\":false"));
    }

    [Fact]
    public async Task Moderator_can_open_the_file_of_a_pending_resource()
    {
        await using var db = TestHarness.CreateDb();
        var storage = new FakeFileStorageService();
        var path = await storage.SaveAsync(
            new MemoryStream(new byte[] { 37, 80, 68, 70 }), "dərs.pdf", CancellationToken.None);

        var author = new ApplicationUser
        {
            Id = Guid.NewGuid(), FullName = "Müəllif", Email = "m@test.az", UserName = "m@test.az"
        };
        db.Users.Add(author);
        var resource = new Resource
        {
            Name = "Gözləyən material",
            Subject = "Kimya",
            Grade = 8,
            Type = ResourceType.Test,
            AuthorId = author.Id,
            Status = ResourceStatus.Pending,
            FilePath = path,
            OriginalFileName = "dərs.pdf"
        };
        db.Resources.Add(resource);
        await db.SaveChangesAsync();

        var admin = new AdminService(db, TestHarness.Commission(), storage, TestHarness.Logger<AdminService>());
        var file = await admin.GetResourceFileAsync(resource.Id, CancellationToken.None);

        file.FileName.Should().Be("dərs.pdf");
        using var buffer = new MemoryStream();
        await file.Content.CopyToAsync(buffer);
        buffer.ToArray().Should().Equal(37, 80, 68, 70);
    }

    private static SupabaseFileStorageService CreateSupabase(FakeSupabase handler) => new(
        new HttpClient(handler),
        Options.Create(new SupabaseStorageOptions
        {
            Url = "https://x.supabase.co/", ServiceKey = "test", Bucket = "mimedu-files"
        }),
        TestHarness.FileStorage(),
        TestHarness.Logger<SupabaseFileStorageService>());

    private sealed record Recorded(HttpMethod Method, string Url, string? ContentType, string? Body);

    /// <summary>Supabase Storage REST API-nin sadə yaddaş modeli.</summary>
    private sealed class FakeSupabase : HttpMessageHandler
    {
        private const string Prefix = "https://x.supabase.co/storage/v1/object/mimedu-files/";

        public List<Recorded> Requests { get; } = new();
        public Dictionary<string, byte[]> Objects { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
            var body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(ct);
            Requests.Add(new Recorded(
                request.Method,
                url,
                request.Content?.Headers.ContentType?.MediaType,
                body is null ? null : Encoding.UTF8.GetString(body)));

            if (url.StartsWith(Prefix) && request.Method == HttpMethod.Post)
            {
                Objects[url[Prefix.Length..]] = body!;
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (url.StartsWith(Prefix) && request.Method == HttpMethod.Get)
            {
                return Objects.TryGetValue(url[Prefix.Length..], out var data)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) }
                    : new HttpResponseMessage(HttpStatusCode.BadRequest)
                    {
                        Content = new StringContent("{\"error\":\"not_found\"}")
                    };
            }

            if (request.Method == HttpMethod.Delete)
            {
                var text = Encoding.UTF8.GetString(body!);
                foreach (var key in Objects.Keys.Where(text.Contains).ToList())
                {
                    Objects.Remove(key);
                }
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            // Bucket: GET → yoxdur, POST → yaradıldı.
            return request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
