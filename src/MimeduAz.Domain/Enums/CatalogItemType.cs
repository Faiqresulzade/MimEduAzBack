namespace MimeduAz.Domain.Enums;

/// <summary>Səbət və sifariş sətirlərində satılan obyektin növü.</summary>
public enum CatalogItemType
{
    Resource = 0,
    Training = 1,
    Exam = 2,
    /// <summary>Müəllim qovluğuna müddətli giriş.</summary>
    Folder = 3,
    /// <summary>Poçtla göndərilən çap kitabı.</summary>
    Book = 4
}
