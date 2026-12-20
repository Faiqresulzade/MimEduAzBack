using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Interfaces;
using SkiaSharp;

namespace MimeduAz.Infrastructure.Images;

public sealed class PosterImageProcessor : IPosterImageProcessor
{
    private const int MaxSide = 1200;
    private const int Quality = 82;

    public static string LastError { get; private set; } = "";

    private readonly ILogger<PosterImageProcessor> _logger;

    public PosterImageProcessor(ILogger<PosterImageProcessor> logger) => _logger = logger;

    public async Task<MemoryStream?> CompressAsync(Stream source, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        try
        {
            using var codec = SKCodec.Create(buffer);
            if (codec is null)
            {
                LastError = "codec";
                return null;
            }

            using var decoded = SKBitmap.Decode(codec);
            if (decoded is null)
            {
                return null;
            }

            using var oriented = ApplyOrientation(decoded, codec.EncodedOrigin);
            var scale = Math.Min(1f, (float)MaxSide / Math.Max(oriented.Width, oriented.Height));
            var width = Math.Max(1, (int)Math.Round(oriented.Width * scale));
            var height = Math.Max(1, (int)Math.Round(oriented.Height * scale));

            // Şəffaf PNG-nin fonu ağ olsun.
            using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            surface.Canvas.Clear(SKColors.White);
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            surface.Canvas.DrawBitmap(oriented, new SKRect(0, 0, width, height), paint);

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Webp, Quality);
            if (data is null)
            {
                return null;
            }

            var result = new MemoryStream();
            data.SaveTo(result);
            result.Position = 0;
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastError = ex.GetType().Name + (ex.InnerException is null ? "" : "/" + ex.InnerException.GetType().Name);
            _logger.LogWarning(ex, "Poster sıxılmadı, orijinal saxlanılır.");
            return null;
        }
    }

    private static SKBitmap ApplyOrientation(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
        {
            return bitmap.Copy();
        }

        var rotated = origin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom
            or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom;
        var result = new SKBitmap(rotated ? bitmap.Height : bitmap.Width, rotated ? bitmap.Width : bitmap.Height);
        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, bitmap.Width / 2f, bitmap.Height / 2f);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(result.Width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, result.Height);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);
        return result;
    }
}
