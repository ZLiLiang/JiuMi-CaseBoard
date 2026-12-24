using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace JiuMiCaseBoard.Api.Services.Exports;

public sealed class CaseSummaryExporter(PdfFontProvider fontProvider)
{
    private const float PageWidth = 595f;  // A4 Portrait
    private const float PageHeight = 842f;
    private const float Margin = 40f;
    private const float FooterHeight = 26f;

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record PdfLine(string Text, float FontSize, bool IsHeading, bool IsMuted, float SpaceBefore, float SpaceAfter);

    public string GenerateMarkdown(CaseExportData data, ExportLanguage lang)
    {
        var labels = ExportLocalization.GetLabels(lang);
        var generatedUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var c = data.Case;
        var sb = new StringBuilder();

        sb.AppendLine($"# JiuMi-CaseBoard · {labels.CaseSummaryTitle}");
        sb.AppendLine();
        sb.AppendLine($"> {labels.GeneratedAt}: {generatedUtc}");
        sb.AppendLine();

        sb.AppendLine($"## {labels.CaseMetadataSection}");
        sb.AppendLine();
        sb.AppendLine($"| {labels.FieldCol} | {labels.ValueCol} |");
        sb.AppendLine($"|---|---|");
        sb.AppendLine($"| {labels.CaseNo} | `{c.CaseNo}` |");
        sb.AppendLine($"| {labels.EmployeeName} | {EscapeMd(c.EmployeeName)} |");
        sb.AppendLine($"| {labels.EmployeeCode} | {EscapeMd(string.IsNullOrWhiteSpace(c.EmployeeCode) ? "-" : c.EmployeeCode)} |");
        sb.AppendLine($"| {labels.Department} | {EscapeMd(string.IsNullOrWhiteSpace(c.Department) ? "-" : c.Department)} |");
        sb.AppendLine($"| {labels.TenureYears} | {c.TenureYears.ToString("0.##", CultureInfo.InvariantCulture)} |");
        sb.AppendLine($"| {labels.Category} | {ExportLocalization.CategoryLabel(c.Category, lang)} |");
        sb.AppendLine($"| {labels.Stage} | {ExportLocalization.StageLabel(c.Stage, lang)} |");
        sb.AppendLine($"| {labels.KeyDeadline} | {c.KeyDeadline?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? labels.NotSetValue} |");
        sb.AppendLine($"| {labels.EstimatedSeverance} | {(c.EstimatedSeverance.HasValue ? $"¥{c.EstimatedSeverance.Value.ToString("N2", CultureInfo.InvariantCulture)}" : labels.NotSetValue)} |");
        sb.AppendLine();

        sb.AppendLine($"## {labels.CaseSummarySection}");
        sb.AppendLine();
        sb.AppendLine(string.IsNullOrWhiteSpace(c.Summary) ? "-" : c.Summary.Trim());
        sb.AppendLine();

        var snapshot = TryParseSeveranceSnapshot(c.SeveranceSnapshotJson);
        if (c.EstimatedSeverance.HasValue || snapshot is not null)
        {
            sb.AppendLine($"## {labels.SeveranceSection}");
            sb.AppendLine();
            if (c.EstimatedSeverance.HasValue)
            {
                sb.AppendLine($"- **{labels.EstimatedSeverance}**: ¥{c.EstimatedSeverance.Value.ToString("N2", CultureInfo.InvariantCulture)}");
            }
            if (snapshot is not null)
            {
                var r = snapshot.Result;
                sb.AppendLine($"- **{labels.SeveranceModeLabel}**: {ExportLocalization.SeveranceModeLabel(r.Mode, lang)} (×{r.Multiplier.ToString("0.##", CultureInfo.InvariantCulture)}, N={r.EffectiveTenureN.ToString("0.##", CultureInfo.InvariantCulture)})");
                if (!string.IsNullOrWhiteSpace(r.AdjustmentNote))
                {
                    sb.AppendLine($"- **{labels.AdjustmentNoteLabel}**: {r.AdjustmentNote}");
                }
                if (r.BreakdownItems.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine($"### {labels.SeveranceBreakdownHeader}");
                    sb.AppendLine();
                    foreach (var item in r.BreakdownItems)
                    {
                        sb.AppendLine($"- **{ExportLocalization.BreakdownKeyLabel(item.Key, lang)}**: {item.Formula} = **¥{item.Amount.ToString("N2", CultureInfo.InvariantCulture)}**");
                    }
                }
            }
            sb.AppendLine();
        }

        sb.AppendLine($"## {labels.TimelineSection}");
        sb.AppendLine();
        if (data.TimelineEvents.Count == 0)
        {
            sb.AppendLine(labels.NoTimelineEventsNotice);
        }
        else
        {
            foreach (var ev in data.TimelineEvents)
            {
                var urgentPrefix = ev.IsUrgent ? $"[{labels.UrgentTag}] " : string.Empty;
                var linked = ev.LinkedEvidence is not null
                    ? $" ({labels.LinkedEvidenceLabel}: `{ev.LinkedEvidence.OriginalFileName}`)"
                    : string.Empty;
                sb.AppendLine($"- **{ev.EventDate:yyyy-MM-dd}** {urgentPrefix}{ev.Description}{linked}");
            }
        }
        sb.AppendLine();

        sb.AppendLine($"## {labels.EvidenceArchiveSection}");
        sb.AppendLine();
        if (data.ActiveEvidenceFiles.Count == 0)
        {
            sb.AppendLine(labels.NoEvidenceFilesNotice);
        }
        else
        {
            sb.AppendLine($"| {labels.FileNameCol} | {labels.FileTypeCol} | {labels.FileSizeCol} | {labels.Sha256Label} |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var ev in data.ActiveEvidenceFiles)
            {
                var typeLabel = ev.IsChatScreenshot ? labels.ChatScreenshotType : labels.GeneralEvidenceType;
                sb.AppendLine($"| {EscapeMd(ev.OriginalFileName)} | {typeLabel} | {FormatFileSize(ev.FileSize)} | `{ev.Sha256Hash}` |");
            }
        }

        return sb.ToString();
    }

    public byte[] GeneratePdf(CaseExportData data, ExportLanguage lang)
    {
        var labels = ExportLocalization.GetLabels(lang);
        var typeface = fontProvider.Typeface;
        var generatedUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var contentWidth = PageWidth - Margin * 2;

        var lines = BuildPdfLines(data, labels, lang, generatedUtc, typeface, contentWidth);
        var pages = Paginate(lines);
        var totalPages = Math.Max(1, pages.Count);

        using var ms = new MemoryStream();
        using (var pdf = SKDocument.CreatePdf(ms))
        {
            for (var pIdx = 0; pIdx < pages.Count; pIdx++)
            {
                using var canvas = pdf.BeginPage(PageWidth, PageHeight);
                canvas.Clear(SKColors.White);

                var y = Margin + 14f;
                foreach (var line in pages[pIdx])
                {
                    y += line.SpaceBefore;
                    using var font = new SKFont(typeface, line.FontSize);
                    var color = line.IsHeading
                        ? new SKColor(0x0F, 0x17, 0x2A)
                        : line.IsMuted
                            ? new SKColor(0x64, 0x74, 0x8B)
                            : new SKColor(0x1E, 0x29, 0x3B);

                    using var paint = new SKPaint { Color = color, IsAntialias = true };
                    canvas.DrawText(line.Text, Margin, y, font, paint);

                    if (line.IsHeading && line.FontSize >= 11.5f)
                    {
                        using var rulePaint = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), StrokeWidth = 0.8f, IsStroke = true };
                        canvas.DrawLine(Margin, y + 4f, PageWidth - Margin, y + 4f, rulePaint);
                    }

                    y += line.FontSize * 1.35f + line.SpaceAfter;
                }

                DrawFooter(canvas, typeface, data, labels, lang, pIdx + 1, totalPages);
                pdf.EndPage();
            }

            pdf.Close();
        }

        return ms.ToArray();
    }

    private static List<PdfLine> BuildPdfLines(
        CaseExportData data,
        ExportLabels labels,
        ExportLanguage lang,
        string generatedUtc,
        SKTypeface typeface,
        float contentWidth)
    {
        var lines = new List<PdfLine>();
        var c = data.Case;

        void AddWrapped(string text, float fontSize, bool isHeading = false, bool isMuted = false, float spaceBefore = 0f, float spaceAfter = 2f)
        {
            using var font = new SKFont(typeface, fontSize);
            var wrapped = PdfTextHelper.WrapText(text, font, contentWidth);
            for (var i = 0; i < wrapped.Count; i++)
            {
                lines.Add(new PdfLine(
                    wrapped[i],
                    fontSize,
                    isHeading,
                    isMuted,
                    SpaceBefore: i == 0 ? spaceBefore : 0f,
                    SpaceAfter: i == wrapped.Count - 1 ? spaceAfter : 1.5f));
            }
        }

        AddWrapped($"JiuMi-CaseBoard · {labels.CaseSummaryTitle}", 16f, isHeading: true, spaceAfter: 6f);
        AddWrapped($"{labels.GeneratedAt}: {generatedUtc}", 8.5f, isMuted: true, spaceAfter: 10f);

        // 1. Metadata
        AddWrapped(labels.CaseMetadataSection, 12f, isHeading: true, spaceBefore: 6f, spaceAfter: 6f);
        AddWrapped($"{labels.CaseNo}: {c.CaseNo}   |   {labels.Stage}: {ExportLocalization.StageLabel(c.Stage, lang)}   |   {labels.Category}: {ExportLocalization.CategoryLabel(c.Category, lang)}", 9.5f);
        AddWrapped($"{labels.EmployeeName}: {c.EmployeeName}   |   {labels.EmployeeCode}: {(string.IsNullOrWhiteSpace(c.EmployeeCode) ? "-" : c.EmployeeCode)}   |   {labels.Department}: {(string.IsNullOrWhiteSpace(c.Department) ? "-" : c.Department)}", 9.5f);
        AddWrapped($"{labels.TenureYears}: {c.TenureYears.ToString("0.##", CultureInfo.InvariantCulture)}   |   {labels.KeyDeadline}: {c.KeyDeadline?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? labels.NotSetValue}   |   {labels.EstimatedSeverance}: {(c.EstimatedSeverance.HasValue ? $"¥{c.EstimatedSeverance.Value.ToString("N2", CultureInfo.InvariantCulture)}" : labels.NotSetValue)}", 9.5f, spaceAfter: 6f);

        // 2. Summary
        AddWrapped(labels.CaseSummarySection, 12f, isHeading: true, spaceBefore: 8f, spaceAfter: 6f);
        AddWrapped(string.IsNullOrWhiteSpace(c.Summary) ? "-" : c.Summary.Trim(), 9.5f, spaceAfter: 6f);

        // 3. Severance
        var snapshot = TryParseSeveranceSnapshot(c.SeveranceSnapshotJson);
        if (c.EstimatedSeverance.HasValue || snapshot is not null)
        {
            AddWrapped(labels.SeveranceSection, 12f, isHeading: true, spaceBefore: 8f, spaceAfter: 6f);
            if (c.EstimatedSeverance.HasValue)
            {
                AddWrapped($"{labels.EstimatedSeverance}: ¥{c.EstimatedSeverance.Value.ToString("N2", CultureInfo.InvariantCulture)}", 10f, isHeading: true, spaceAfter: 3f);
            }
            if (snapshot is not null)
            {
                var r = snapshot.Result;
                AddWrapped($"{labels.SeveranceModeLabel}: {ExportLocalization.SeveranceModeLabel(r.Mode, lang)} (×{r.Multiplier.ToString("0.##", CultureInfo.InvariantCulture)}, N={r.EffectiveTenureN.ToString("0.##", CultureInfo.InvariantCulture)})", 9f, isMuted: true, spaceAfter: 2f);
                if (!string.IsNullOrWhiteSpace(r.AdjustmentNote))
                {
                    AddWrapped($"{labels.AdjustmentNoteLabel}: {r.AdjustmentNote}", 9f, isMuted: true, spaceAfter: 3f);
                }
                foreach (var item in r.BreakdownItems)
                {
                    AddWrapped($"• {ExportLocalization.BreakdownKeyLabel(item.Key, lang)}: {item.Formula} = ¥{item.Amount.ToString("N2", CultureInfo.InvariantCulture)}", 9f, spaceAfter: 2f);
                }
            }
        }

        // 4. Timeline
        AddWrapped(labels.TimelineSection, 12f, isHeading: true, spaceBefore: 10f, spaceAfter: 6f);
        if (data.TimelineEvents.Count == 0)
        {
            AddWrapped(labels.NoTimelineEventsNotice, 9.5f, isMuted: true);
        }
        else
        {
            foreach (var ev in data.TimelineEvents)
            {
                var urgent = ev.IsUrgent ? $"[{labels.UrgentTag}] " : string.Empty;
                var linked = ev.LinkedEvidence is not null ? $" ({labels.LinkedEvidenceLabel}: {ev.LinkedEvidence.OriginalFileName})" : string.Empty;
                AddWrapped($"• {ev.EventDate:yyyy-MM-dd}  {urgent}{ev.Description}{linked}", 9.5f, spaceAfter: 3f);
            }
        }

        // 5. Evidence Inventory
        AddWrapped(labels.EvidenceArchiveSection, 12f, isHeading: true, spaceBefore: 10f, spaceAfter: 6f);
        if (data.ActiveEvidenceFiles.Count == 0)
        {
            AddWrapped(labels.NoEvidenceFilesNotice, 9.5f, isMuted: true);
        }
        else
        {
            foreach (var ev in data.ActiveEvidenceFiles)
            {
                var typeLabel = ev.IsChatScreenshot ? labels.ChatScreenshotType : labels.GeneralEvidenceType;
                AddWrapped($"• {ev.OriginalFileName}  [{typeLabel} · {FormatFileSize(ev.FileSize)}]", 9.5f, spaceAfter: 1f);
                AddWrapped($"  {labels.Sha256Label}: {ev.Sha256Hash}", 8f, isMuted: true, spaceAfter: 4f);
            }
        }

        return lines;
    }

    private static List<List<PdfLine>> Paginate(List<PdfLine> lines)
    {
        var pages = new List<List<PdfLine>>();
        var current = new List<PdfLine>();
        var maxY = PageHeight - Margin - FooterHeight;
        var y = Margin + 14f;

        foreach (var line in lines)
        {
            var needed = line.SpaceBefore + line.FontSize * 1.35f + line.SpaceAfter;
            if (current.Count > 0 && y + needed > maxY)
            {
                pages.Add(current);
                current = [];
                y = Margin + 14f;
            }
            current.Add(line);
            y += needed;
        }

        if (current.Count > 0 || pages.Count == 0)
        {
            pages.Add(current);
        }

        return pages;
    }

    private static void DrawFooter(
        SKCanvas canvas,
        SKTypeface typeface,
        CaseExportData data,
        ExportLabels labels,
        ExportLanguage lang,
        int currentPage,
        int totalPages)
    {
        using var font = new SKFont(typeface, 8f);
        using var mutedPaint = new SKPaint { Color = new SKColor(0x64, 0x74, 0x8B), IsAntialias = true };
        using var linePaint = new SKPaint { Color = new SKColor(0xE2, 0xE8, 0xF0), StrokeWidth = 0.8f, IsStroke = true };

        var lineY = PageHeight - Margin - FooterHeight + 6f;
        canvas.DrawLine(Margin, lineY, PageWidth - Margin, lineY, linePaint);

        var textY = PageHeight - Margin - 4f;
        canvas.DrawText($"JiuMi-CaseBoard · {data.Case.CaseNo} · {labels.CaseSummaryTitle}", Margin, textY, font, mutedPaint);

        var pageText = ExportLocalization.PageNumber(currentPage, totalPages, lang);
        var pageW = font.MeasureText(pageText);
        canvas.DrawText(pageText, PageWidth - Margin - pageW, textY, font, mutedPaint);
    }

    private static SeveranceSnapshot? TryParseSeveranceSnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<SeveranceSnapshot>(json, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    private static string EscapeMd(string value) => value.Replace("|", "\\|");

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.00} MB";
    }
}
