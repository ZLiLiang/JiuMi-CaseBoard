using System.Text.Json;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using SkiaSharp;

namespace JiuMiCaseBoard.Api.Services.Exports;

public sealed class ChatOcrPdfExporter(
    IEvidenceStorage storage,
    PdfFontProvider fontProvider)
{
    private const float PageWidth = 842f;  // A4 Landscape
    private const float PageHeight = 595f;
    private const float Margin = 32f;
    private const float HeaderHeight = 64f;
    private const float FooterHeight = 24f;
    private const float ColumnGap = 20f;
    private const float LeftColumnWidth = 310f;

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private sealed record NormalizedBbox(double X, double Y, double W, double H);

    private sealed record NumberedMessage(
        int Number,
        ChatOcrMessage Message,
        NormalizedBbox? Bbox,
        List<string> WrappedLines,
        float CardHeight);

    private sealed record ScreenshotPagePlan(
        EvidenceFile? Screenshot,
        int ScreenshotIndex,
        int TotalScreenshots,
        bool IsContinuation,
        List<NumberedMessage> AllScreenshotMessages,
        List<NumberedMessage> PageMessages);

    public async Task<byte[]> GenerateAsync(
        CaseExportData data,
        ExportLanguage lang,
        CancellationToken ct = default)
    {
        var labels = ExportLocalization.GetLabels(lang);
        var typeface = fontProvider.Typeface;
        var generatedUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'");

        var rightColumnX = Margin + LeftColumnWidth + ColumnGap;
        var rightColumnWidth = PageWidth - Margin - rightColumnX;
        var contentTop = Margin + HeaderHeight + 18f;
        var contentBottom = PageHeight - Margin - FooterHeight;
        var availableDialogueHeight = contentBottom - contentTop - 22f;

        using var bodyFont = new SKFont(typeface, 9.5f);
        var cardTextWidth = rightColumnWidth - 20f;

        // Pre-plan pages so total page count is exact for "Page X / Y"
        var pagePlans = BuildPagePlans(data, bodyFont, cardTextWidth, availableDialogueHeight);
        var totalPages = Math.Max(1, pagePlans.Count);

        // Pre-load screenshot bitmaps read-only from IEvidenceStorage
        var bitmaps = new Dictionary<int, SKBitmap?>();
        try
        {
            foreach (var shot in data.ChatScreenshots)
            {
                ct.ThrowIfCancellationRequested();
                bitmaps[shot.Id] = await TryLoadBitmapAsync(shot.StorageRelativePath, ct);
            }

            using var output = new MemoryStream();
            using (var pdf = SKDocument.CreatePdf(output))
            {
                for (var i = 0; i < pagePlans.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var plan = pagePlans[i];
                    var pageNum = i + 1;

                    using var canvas = pdf.BeginPage(PageWidth, PageHeight);
                    canvas.Clear(SKColors.White);

                    DrawHeader(canvas, typeface, data, labels, lang, generatedUtc);

                    if (plan.Screenshot is null)
                    {
                        DrawEmptyNotice(canvas, typeface, labels, contentTop);
                    }
                    else
                    {
                        bitmaps.TryGetValue(plan.Screenshot.Id, out var bitmap);
                        DrawScreenshotSectionHeader(
                            canvas, typeface, plan, labels, contentTop - 16f);
                        DrawLeftScreenshotColumn(
                            canvas, typeface, bitmap, plan, labels,
                            Margin, contentTop + 4f, LeftColumnWidth, contentBottom - contentTop - 8f);
                        DrawRightDialogueColumn(
                            canvas, typeface, bodyFont, plan, labels, lang,
                            rightColumnX, contentTop + 4f, rightColumnWidth, contentBottom - contentTop - 8f);
                    }

                    DrawFooter(canvas, typeface, data, labels, lang, pageNum, totalPages);
                    pdf.EndPage();
                }

                pdf.Close();
            }

            return output.ToArray();
        }
        finally
        {
            foreach (var bmp in bitmaps.Values)
            {
                bmp?.Dispose();
            }
        }
    }

    private async Task<SKBitmap?> TryLoadBitmapAsync(string storageRelativePath, CancellationToken ct)
    {
        try
        {
            await using var stream = await storage.OpenReadAsync(storageRelativePath, ct);
            if (stream is null)
            {
                return null;
            }
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, ct);
            ms.Position = 0;
            return SKBitmap.Decode(ms);
        }
        catch
        {
            return null;
        }
    }

    private static List<ScreenshotPagePlan> BuildPagePlans(
        CaseExportData data,
        SKFont bodyFont,
        float cardTextWidth,
        float availableDialogueHeight)
    {
        var plans = new List<ScreenshotPagePlan>();
        if (data.ChatScreenshots.Count == 0)
        {
            plans.Add(new ScreenshotPagePlan(null, 0, 0, false, [], []));
            return plans;
        }

        const float lineHeight = 13.5f;
        const float cardHeaderHeight = 18f;
        const float cardPadding = 12f;
        const float cardGap = 7f;

        for (var sIdx = 0; sIdx < data.ChatScreenshots.Count; sIdx++)
        {
            var shot = data.ChatScreenshots[sIdx];
            var rawMessages = data.MessagesByScreenshotId.TryGetValue(shot.Id, out var list)
                ? list
                : [];

            var numbered = new List<NumberedMessage>(rawMessages.Count);
            for (var mIdx = 0; mIdx < rawMessages.Count; mIdx++)
            {
                var msg = rawMessages[mIdx];
                var wrapped = PdfTextHelper.WrapText(msg.TextContent, bodyFont, cardTextWidth);
                var height = cardHeaderHeight + (wrapped.Count * lineHeight) + cardPadding;
                numbered.Add(new NumberedMessage(
                    Number: mIdx + 1,
                    Message: msg,
                    Bbox: TryParseBbox(msg.BboxJson),
                    WrappedLines: wrapped,
                    CardHeight: height));
            }

            if (numbered.Count == 0)
            {
                plans.Add(new ScreenshotPagePlan(shot, sIdx + 1, data.ChatScreenshots.Count, false, numbered, []));
                continue;
            }

            var currentBatch = new List<NumberedMessage>();
            var usedHeight = 0f;
            var isContinuation = false;

            foreach (var item in numbered)
            {
                var needed = item.CardHeight + (currentBatch.Count > 0 ? cardGap : 0f);
                if (currentBatch.Count > 0 && usedHeight + needed > availableDialogueHeight)
                {
                    plans.Add(new ScreenshotPagePlan(
                        shot, sIdx + 1, data.ChatScreenshots.Count, isContinuation, numbered, currentBatch));
                    currentBatch = [];
                    usedHeight = 0f;
                    isContinuation = true;
                }

                currentBatch.Add(item);
                usedHeight += item.CardHeight + cardGap;
            }

            if (currentBatch.Count > 0)
            {
                plans.Add(new ScreenshotPagePlan(
                    shot, sIdx + 1, data.ChatScreenshots.Count, isContinuation, numbered, currentBatch));
            }
        }

        return plans;
    }

    private static void DrawHeader(
        SKCanvas canvas,
        SKTypeface typeface,
        CaseExportData data,
        ExportLabels labels,
        ExportLanguage lang,
        string generatedUtc)
    {
        using var titleFont = new SKFont(typeface, 15f);
        using var metaFont = new SKFont(typeface, 8.5f);
        using var darkPaint = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true };
        using var mutedPaint = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true };
        using var borderPaint = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), StrokeWidth = 1f, IsStroke = true };

        var titleY = Margin + 16f;
        canvas.DrawText($"JiuMi-CaseBoard · {labels.OcrPdfTitle}", Margin, titleY, titleFont, darkPaint);

        var metaLine1 =
            $"{labels.CaseNo}: {data.Case.CaseNo}   |   " +
            $"{labels.EmployeeName}: {data.Case.EmployeeName}" +
            (string.IsNullOrWhiteSpace(data.Case.Department) ? "" : $" ({data.Case.Department})") +
            $"   |   {labels.Stage}: {ExportLocalization.StageLabel(data.Case.Stage, lang)}" +
            $"   |   {labels.Category}: {ExportLocalization.CategoryLabel(data.Case.Category, lang)}";

        var metaLine2 = $"{labels.GeneratedAt}: {generatedUtc}";

        canvas.DrawText(
            PdfTextHelper.TruncateToWidth(metaLine1, metaFont, PageWidth - Margin * 2),
            Margin, titleY + 18f, metaFont, mutedPaint);
        canvas.DrawText(metaLine2, Margin, titleY + 32f, metaFont, mutedPaint);

        var lineY = Margin + HeaderHeight - 6f;
        canvas.DrawLine(Margin, lineY, PageWidth - Margin, lineY, borderPaint);
    }

    private static void DrawEmptyNotice(
        SKCanvas canvas,
        SKTypeface typeface,
        ExportLabels labels,
        float contentTop)
    {
        using var boxPaint = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), IsAntialias = true };
        using var strokePaint = new SKPaint { Color = new SKColor(0xE2, 0xE8, 0xF0), StrokeWidth = 1f, IsStroke = true };
        using var font = new SKFont(typeface, 11f);
        using var textPaint = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true };

        var rect = new SKRect(Margin, contentTop + 20f, PageWidth - Margin, contentTop + 96f);
        canvas.DrawRoundRect(rect, 8f, 8f, boxPaint);
        canvas.DrawRoundRect(rect, 8f, 8f, strokePaint);
        canvas.DrawText(labels.NoChatScreenshotsNotice, Margin + 20f, contentTop + 62f, font, textPaint);
    }

    private static void DrawScreenshotSectionHeader(
        SKCanvas canvas,
        SKTypeface typeface,
        ScreenshotPagePlan plan,
        ExportLabels labels,
        float y)
    {
        var shot = plan.Screenshot!;
        using var font = new SKFont(typeface, 9f);
        using var boldPaint = new SKPaint { Color = new SKColor(0x1E, 0x29, 0x3B), IsAntialias = true };
        using var mutedPaint = new SKPaint { Color = new SKColor(0x64, 0x74, 0x8B), IsAntialias = true };

        var cont = plan.IsContinuation ? labels.ContinuationSuffix : string.Empty;
        var leftText = $"{labels.ScreenshotSectionPrefix} {plan.ScreenshotIndex}/{plan.TotalScreenshots}: {shot.OriginalFileName}{cont}";
        canvas.DrawText(
            PdfTextHelper.TruncateToWidth(leftText, font, PageWidth - Margin * 2 - 220f),
            Margin, y, font, boldPaint);

        var hashShort = shot.Sha256Hash.Length > 16 ? shot.Sha256Hash[..16] + "…" : shot.Sha256Hash;
        var rightText = $"{labels.Sha256Label}: {hashShort}";
        var rightW = font.MeasureText(rightText);
        canvas.DrawText(rightText, PageWidth - Margin - rightW, y, font, mutedPaint);
    }

    private static void DrawLeftScreenshotColumn(
        SKCanvas canvas,
        SKTypeface typeface,
        SKBitmap? bitmap,
        ScreenshotPagePlan plan,
        ExportLabels labels,
        float x,
        float y,
        float width,
        float height)
    {
        using var colFont = new SKFont(typeface, 8.5f);
        using var labelPaint = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true };
        using var frameBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), IsAntialias = true };
        using var frameBorder = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), StrokeWidth = 1f, IsStroke = true };

        canvas.DrawText(labels.OriginalScreenshotColumn, x, y + 10f, colFont, labelPaint);
        var frameTop = y + 18f;
        var frameRect = new SKRect(x, frameTop, x + width, y + height);
        canvas.DrawRoundRect(frameRect, 6f, 6f, frameBg);
        canvas.DrawRoundRect(frameRect, 6f, 6f, frameBorder);

        if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            canvas.DrawText(labels.ImageUnavailableNotice, x + 16f, frameTop + 36f, colFont, labelPaint);
            return;
        }

        const float pad = 8f;
        var innerW = frameRect.Width - pad * 2;
        var innerH = frameRect.Height - pad * 2;
        var scale = Math.Min(innerW / bitmap.Width, innerH / bitmap.Height);
        var drawW = bitmap.Width * scale;
        var drawH = bitmap.Height * scale;
        var drawX = frameRect.Left + (frameRect.Width - drawW) / 2f;
        var drawY = frameRect.Top + (frameRect.Height - drawH) / 2f;
        var destRect = new SKRect(drawX, drawY, drawX + drawW, drawY + drawH);

        canvas.DrawBitmap(bitmap, destRect);

        // Draw numbered bounding-box overlays for all messages on this screenshot
        var pageNumbers = plan.PageMessages.Select(m => m.Number).ToHashSet();
        using var badgeFont = new SKFont(typeface, 7.5f);
        using var whitePaint = new SKPaint { Color = SKColors.White, IsAntialias = true };

        foreach (var item in plan.AllScreenshotMessages)
        {
            if (item.Bbox is null || item.Bbox.W <= 0 || item.Bbox.H <= 0)
            {
                continue;
            }

            var isOnCurrentPage = pageNumbers.Contains(item.Number);
            var bx = drawX + (float)(item.Bbox.X * drawW);
            var by = drawY + (float)(item.Bbox.Y * drawH);
            var bw = (float)(item.Bbox.W * drawW);
            var bh = (float)(item.Bbox.H * drawH);
            var boxRect = new SKRect(bx, by, bx + bw, by + bh);

            var strokeColor = isOnCurrentPage
                ? new SKColor(0xDC, 0x26, 0x26) // Red highlight
                : new SKColor(0x94, 0xA3, 0xB8); // Muted slate for boxes from other continuation pages
            var fillColor = isOnCurrentPage
                ? new SKColor(0xDC, 0x26, 0x26, 0x26)
                : new SKColor(0x94, 0xA3, 0xB8, 0x1A);

            using var fillPaint = new SKPaint { Color = fillColor, IsAntialias = true };
            using var strokePaint = new SKPaint { Color = strokeColor, StrokeWidth = isOnCurrentPage ? 1.5f : 0.9f, IsStroke = true, IsAntialias = true };
            canvas.DrawRect(boxRect, fillPaint);
            canvas.DrawRect(boxRect, strokePaint);

            // Numbered badge at top-left of bounding box
            var badgeText = item.Number.ToString();
            var badgeW = Math.Max(13f, badgeFont.MeasureText(badgeText) + 6f);
            const float badgeH = 11f;
            var badgeRect = new SKRect(
                Math.Max(drawX, bx - 1f),
                Math.Max(drawY, by - badgeH + 2f),
                Math.Max(drawX, bx - 1f) + badgeW,
                Math.Max(drawY, by - badgeH + 2f) + badgeH);

            using var badgeBg = new SKPaint { Color = strokeColor, IsAntialias = true };
            canvas.DrawRoundRect(badgeRect, 2.5f, 2.5f, badgeBg);
            canvas.DrawText(badgeText, badgeRect.Left + 3f, badgeRect.Bottom - 2.5f, badgeFont, whitePaint);
        }
    }

    private static void DrawRightDialogueColumn(
        SKCanvas canvas,
        SKTypeface typeface,
        SKFont bodyFont,
        ScreenshotPagePlan plan,
        ExportLabels labels,
        ExportLanguage lang,
        float x,
        float y,
        float width,
        float height)
    {
        using var colFont = new SKFont(typeface, 8.5f);
        using var metaFont = new SKFont(typeface, 8f);
        using var labelPaint = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true };
        using var bodyPaint = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true };

        canvas.DrawText(labels.ReconstructedDialogueColumn, x, y + 10f, colFont, labelPaint);
        var cursorY = y + 20f;

        if (plan.PageMessages.Count == 0)
        {
            canvas.DrawText(labels.NoMessagesOnScreenshotNotice, x + 4f, cursorY + 18f, colFont, labelPaint);
            return;
        }

        const float lineHeight = 13.5f;
        const float cardGap = 7f;

        foreach (var item in plan.PageMessages)
        {
            var cardRect = new SKRect(x, cursorY, x + width, cursorY + item.CardHeight);
            var (bgColor, borderColor, accentColor) = GetSpeakerColors(item.Message.SpeakerRole);

            using var bgPaint = new SKPaint { Color = bgColor, IsAntialias = true };
            using var borderPaint = new SKPaint { Color = borderColor, StrokeWidth = 0.8f, IsStroke = true, IsAntialias = true };
            using var accentPaint = new SKPaint { Color = accentColor, IsAntialias = true };

            canvas.DrawRoundRect(cardRect, 5f, 5f, bgPaint);
            canvas.DrawRoundRect(cardRect, 5f, 5f, borderPaint);

            var speakerText = ExportLocalization.SpeakerLabel(item.Message.SpeakerRole, lang);
            var headerText = $"[{item.Number}] {speakerText}";
            if (!string.IsNullOrWhiteSpace(item.Message.MessageTimeText))
            {
                headerText += $" · {item.Message.MessageTimeText}";
            }
            if (item.Message.IsHumanEdited)
            {
                headerText += $" · [{labels.HumanEditedTag}]";
            }

            canvas.DrawText(
                PdfTextHelper.TruncateToWidth(headerText, metaFont, width - 20f),
                x + 10f, cursorY + 13f, metaFont, accentPaint);

            var textY = cursorY + 26f;
            foreach (var line in item.WrappedLines)
            {
                canvas.DrawText(line, x + 10f, textY, bodyFont, bodyPaint);
                textY += lineHeight;
            }

            cursorY += item.CardHeight + cardGap;
            if (cursorY > y + height)
            {
                break;
            }
        }
    }

    private static (SKColor Bg, SKColor Border, SKColor Accent) GetSpeakerColors(SpeakerRole role) => role switch
    {
        SpeakerRole.HR => (new SKColor(0xEC, 0xFD, 0xF5), new SKColor(0xA7, 0xF3, 0xD0), new SKColor(0x04, 0x78, 0x57)),
        SpeakerRole.Employee => (new SKColor(0xEF, 0xF6, 0xFF), new SKColor(0xBF, 0xDB, 0xFE), new SKColor(0x1D, 0x4E, 0xD8)),
        SpeakerRole.Timestamp => (new SKColor(0xF8, 0xFA, 0xFC), new SKColor(0xE2, 0xE8, 0xF0), new SKColor(0x47, 0x55, 0x69)),
        SpeakerRole.System => (new SKColor(0xFF, 0xFB, 0xEB), new SKColor(0xFD, 0xE6, 0x8A), new SKColor(0xB4, 0x53, 0x09)),
        _ => (new SKColor(0xF8, 0xFA, 0xFC), new SKColor(0xE2, 0xE8, 0xF0), new SKColor(0x33, 0x41, 0x55))
    };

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

        var lineY = PageHeight - Margin - FooterHeight + 4f;
        canvas.DrawLine(Margin, lineY, PageWidth - Margin, lineY, linePaint);

        var textY = PageHeight - Margin - 4f;
        canvas.DrawText($"JiuMi-CaseBoard · {data.Case.CaseNo} · {labels.OcrPdfTitle}", Margin, textY, font, mutedPaint);

        var pageText = ExportLocalization.PageNumber(currentPage, totalPages, lang);
        var pageW = font.MeasureText(pageText);
        canvas.DrawText(pageText, PageWidth - Margin - pageW, textY, font, mutedPaint);
    }

    private static NormalizedBbox? TryParseBbox(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            var box = JsonSerializer.Deserialize<NormalizedBbox>(json, JsonOpts);
            if (box is null || box.W <= 0 || box.H <= 0)
            {
                return null;
            }
            return box;
        }
        catch
        {
            return null;
        }
    }
}
