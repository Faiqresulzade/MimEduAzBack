using MimeduAz.Contracts.Ksq;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Application.Common.Mappings;

public static class KsqMappings
{
    public static KsqTestDto ToDto(this KsqTest test) => new(
        test.Id,
        test.Name,
        test.ClosedPoints,
        test.OpenPoints,
        test.KeyA,
        test.KeyB,
        test.CreatedAt,
        test.UpdatedAt,
        Fit(test.ClosedStandards, test.ClosedPoints.Count, string.Empty),
        Fit(test.OpenStandards, test.OpenPoints.Count, string.Empty),
        Fit(test.OpenQuestions, test.OpenPoints.Count, new KsqOpenQuestion())
            .Select(q => new KsqOpenQuestionDto { Sual = q.Sual, Meyar = q.Meyar, Cavab = q.Cavab })
            .ToList(),
        test.Fenn,
        test.KsqNo);

    public static KsqProfileDto ToDto(this KsqProfile? profile) => new(
        profile?.School ?? string.Empty,
        profile?.Teacher ?? string.Empty,
        (profile?.ClassSizes ?? new List<KsqClassSize>())
            .Select(c => new KsqClassSizeDto { Sinif = c.Sinif, Count = c.Count })
            .ToList());

    /// <summary>Köhnə testlərdə bu siyahılar boşdur — sual sayına gətirilir ki, frontend indekslə işləyə bilsin.</summary>
    private static List<T> Fit<T>(IEnumerable<T>? source, int length, T fill)
    {
        var list = (source ?? Enumerable.Empty<T>()).Take(length).ToList();
        while (list.Count < length)
        {
            list.Add(fill);
        }

        return list;
    }

    public static KsqResultDto ToDto(this KsqResult result) => new(
        result.Id,
        result.TestName,
        result.TestId,
        result.Sinif,
        result.Ad,
        result.Variant,
        result.Kod,
        result.Answers,
        result.OpenScores,
        result.Score,
        result.MaxScore,
        result.WrongQuestions,
        result.CreatedAt);
}
