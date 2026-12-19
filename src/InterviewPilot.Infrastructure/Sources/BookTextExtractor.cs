using System.Text;
using InterviewPilot.Application.Interfaces;
using UglyToad.PdfPig;

namespace InterviewPilot.Infrastructure.Sources;

/// <summary>One page of extracted text. For text files a "page" is a part of about 3,000 characters.</summary>
internal sealed record ExtractedPage(int Number, string Text);

/// <summary>Pulls plain text out of uploaded books: PDF (with PdfPig), TXT and Markdown.</summary>
internal static class BookTextExtractor
{
    public static readonly IReadOnlyList<string> SupportedExtensions = [".pdf", ".txt", ".md"];

    private const int TextPartSize = 3000;

    /// <exception cref="SourceLibraryException">Unsupported type or unreadable file.</exception>
    public static IReadOnlyList<ExtractedPage> Extract(string fileName, byte[] content)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension switch
        {
            ".pdf" => ExtractPdf(content),
            ".txt" or ".md" => SplitIntoParts(DecodeText(content)),
            _ => throw new SourceLibraryException(
                $"\"{Path.GetFileName(fileName)}\" isn't supported. Upload a PDF, TXT or MD file.")
        };
    }

    private static List<ExtractedPage> ExtractPdf(byte[] content)
    {
        try
        {
            using var document = PdfDocument.Open(content);
            var pages = new List<ExtractedPage>();
            foreach (var page in document.GetPages())
            {
                // Joining the words gives clean spacing; page.Text can run words together.
                var text = string.Join(' ', page.GetWords().Select(w => w.Text));
                if (!string.IsNullOrWhiteSpace(text)) pages.Add(new ExtractedPage(page.Number, text));
            }
            return pages;
        }
        catch (Exception ex) when (ex is not SourceLibraryException)
        {
            throw new SourceLibraryException(
                "Couldn't read this PDF. It may be password-protected or damaged. Try another copy, or save it as a TXT file.", ex);
        }
    }

    private static string DecodeText(byte[] content)
    {
        using var reader = new StreamReader(new MemoryStream(content), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>Splits a long text into parts at paragraph breaks, so citations can say "part 12".</summary>
    internal static List<ExtractedPage> SplitIntoParts(string text)
    {
        var parts = new List<ExtractedPage>();
        var current = new StringBuilder();

        foreach (var paragraph in text.Replace("\r\n", "\n").Split("\n\n"))
        {
            if (current.Length > 0 && current.Length + paragraph.Length > TextPartSize)
            {
                parts.Add(new ExtractedPage(parts.Count + 1, current.ToString().Trim()));
                current.Clear();
            }
            current.Append(paragraph).Append("\n\n");
        }

        if (current.ToString().Trim() is { Length: > 0 } rest) parts.Add(new ExtractedPage(parts.Count + 1, rest));
        return parts;
    }
}
