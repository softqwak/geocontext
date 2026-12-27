using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace GeoContext;

/// <summary>Читает текстовый слой PDF по страницам в порядке расположения фрагментов.</summary>
internal static class PdfText
{
    /// <summary>Возвращает номера страниц оригинала и их текст.</summary>
    public static List<(int Number, string Text)> Read(Stream stream)
    {
        try
        {
            using var document = PdfDocument.Open(stream);
            return document.GetPages().Select(page => (page.Number, ContentOrderTextExtractor.GetText(page))).ToList();
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException or IOException))
        {
            throw new InvalidDataException("Не удалось прочитать PDF.", ex);
        }
    }
}
