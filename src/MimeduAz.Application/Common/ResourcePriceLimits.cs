using System.Globalization;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Common;

/// <summary>
/// Ödənişli resursun yol verilən qiyməti (AZN), tipinə görə. Yalnız yeni yüklənən materiala aiddir.
/// Saytda eyni rəqəmlər: src/lib/constants.ts (RESOURCE_PRICE_MAX) — ikisi birlikdə dəyişdirilir.
/// </summary>
public static class ResourcePriceLimits
{
    public const decimal Min = 0.50m;

    public static decimal Max(ResourceType type) => type switch
    {
        ResourceType.Test or ResourceType.WorkSheet => 1.50m,
        ResourceType.Presentation => 3m,
        _ => 5m
    };

    public static bool IsAllowed(ResourceType type, decimal price) => price >= Min && price <= Max(type);

    public static string Message(ResourceType type) =>
        $"Bu tip materialın qiyməti {Format(Min)} ₼ ilə {Format(Max(type))} ₼ arasında olmalıdır.";

    private static string Format(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
}
