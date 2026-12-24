using System.Text;
using SkiaSharp;

namespace JiuMiCaseBoard.Api.Services.Exports;

public static class PdfTextHelper
{
    public static List<string> WrapText(string? text, SKFont font, float maxWidth)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text))
        {
            result.Add(string.Empty);
            return result;
        }

        var paragraphs = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var paragraph in paragraphs)
        {
            if (paragraph.Length == 0)
            {
                result.Add(string.Empty);
                continue;
            }

            var current = new StringBuilder();
            foreach (var ch in paragraph)
            {
                current.Append(ch);
                if (font.MeasureText(current.ToString()) > maxWidth && current.Length > 1)
                {
                    current.Length -= 1;
                    result.Add(current.ToString());
                    current.Clear();
                    current.Append(ch);
                }
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }
        }

        return result;
    }

    public static string TruncateToWidth(string text, SKFont font, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || font.MeasureText(text) <= maxWidth)
        {
            return text;
        }

        const string ellipsis = "…";
        var sb = new StringBuilder();
        foreach (var ch in text)
        {
            if (font.MeasureText(sb.ToString() + ch + ellipsis) > maxWidth)
            {
                break;
            }
            sb.Append(ch);
        }
        return sb.Append(ellipsis).ToString();
    }
}
