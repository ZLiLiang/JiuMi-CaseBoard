using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using JiuMiCaseBoard.Api.Domain;

namespace JiuMiCaseBoard.Api.Services.Exports;

public sealed class ChatTranscriptDocxExporter
{
    public byte[] Generate(CaseExportData data, ExportLanguage lang)
    {
        var labels = ExportLocalization.GetLabels(lang);
        var generatedUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'");

        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = new Document();
            var body = mainPart.Document.AppendChild(new Body());

            // Title
            body.AppendChild(CreateParagraph(
                $"JiuMi-CaseBoard · {labels.OcrDocxTitle}",
                fontSizeHalfPoints: "32",
                bold: true,
                colorHex: "0F172A",
                spaceAfter: "160"));

            // Case Metadata Table
            var metaRows = new (string Label, string Value)[]
            {
                (labels.CaseNo, data.Case.CaseNo),
                (labels.EmployeeName, data.Case.EmployeeName),
                (labels.EmployeeCode, string.IsNullOrWhiteSpace(data.Case.EmployeeCode) ? "-" : data.Case.EmployeeCode),
                (labels.Department, string.IsNullOrWhiteSpace(data.Case.Department) ? "-" : data.Case.Department),
                (labels.Category, ExportLocalization.CategoryLabel(data.Case.Category, lang)),
                (labels.Stage, ExportLocalization.StageLabel(data.Case.Stage, lang)),
                (labels.KeyDeadline, data.Case.KeyDeadline?.ToString("yyyy-MM-dd") ?? labels.NotSetValue),
                (labels.GeneratedAt, generatedUtc)
            };
            body.AppendChild(CreateMetadataTable(metaRows));
            body.AppendChild(CreateParagraph(string.Empty, fontSizeHalfPoints: "16", spaceAfter: "120"));

            if (data.ChatScreenshots.Count == 0)
            {
                body.AppendChild(CreateParagraph(
                    labels.NoChatScreenshotsNotice,
                    fontSizeHalfPoints: "21",
                    colorHex: "475569",
                    spaceAfter: "120"));
            }
            else
            {
                for (var idx = 0; idx < data.ChatScreenshots.Count; idx++)
                {
                    var shot = data.ChatScreenshots[idx];
                    var heading = $"{labels.ScreenshotSectionPrefix} {idx + 1}/{data.ChatScreenshots.Count}: {shot.OriginalFileName}";
                    body.AppendChild(CreateParagraph(
                        heading,
                        fontSizeHalfPoints: "24",
                        bold: true,
                        colorHex: "1E293B",
                        spaceBefore: "160",
                        spaceAfter: "60"));

                    body.AppendChild(CreateParagraph(
                        $"{labels.Sha256Label}: {shot.Sha256Hash}",
                        fontSizeHalfPoints: "17",
                        colorHex: "64748B",
                        spaceAfter: "100"));

                    var messages = data.MessagesByScreenshotId.TryGetValue(shot.Id, out var list)
                        ? list
                        : [];

                    if (messages.Count == 0)
                    {
                        body.AppendChild(CreateParagraph(
                            labels.NoMessagesOnScreenshotNotice,
                            fontSizeHalfPoints: "20",
                            colorHex: "64748B",
                            spaceAfter: "120"));
                        continue;
                    }

                    for (var mIdx = 0; mIdx < messages.Count; mIdx++)
                    {
                        var msg = messages[mIdx];
                        var speakerLabel = ExportLocalization.SpeakerLabel(msg.SpeakerRole, lang);
                        var speakerColor = GetSpeakerHexColor(msg.SpeakerRole);

                        var prefix = $"[{mIdx + 1}] {speakerLabel}";
                        if (!string.IsNullOrWhiteSpace(msg.MessageTimeText))
                        {
                            prefix += $" ({msg.MessageTimeText})";
                        }
                        if (msg.IsHumanEdited)
                        {
                            prefix += $" [{labels.HumanEditedTag}]";
                        }

                        var p = new Paragraph(
                            new ParagraphProperties(
                                new SpacingBetweenLines { Before = "40", After = "80", Line = "276", LineRule = LineSpacingRuleValues.Auto }));

                        p.AppendChild(CreateRun(prefix + ": ", "20", bold: true, colorHex: speakerColor));
                        p.AppendChild(CreateRun(msg.TextContent, "20", bold: false, colorHex: "0F172A"));
                        body.AppendChild(p);
                    }
                }
            }

            mainPart.Document.Save();
        }

        return ms.ToArray();
    }

    private static string GetSpeakerHexColor(SpeakerRole role) => role switch
    {
        SpeakerRole.HR => "047857",
        SpeakerRole.Employee => "1D4ED8",
        SpeakerRole.Timestamp => "475569",
        SpeakerRole.System => "B45309",
        _ => "334155"
    };

    private static Table CreateMetadataTable((string Label, string Value)[] rows)
    {
        var table = new Table();
        var props = new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" }));
        table.AppendChild(props);

        for (var i = 0; i < rows.Length; i += 2)
        {
            var tr = new TableRow();
            AppendMetaPairCells(tr, rows[i].Label, rows[i].Value);
            if (i + 1 < rows.Length)
            {
                AppendMetaPairCells(tr, rows[i + 1].Label, rows[i + 1].Value);
            }
            else
            {
                AppendMetaPairCells(tr, string.Empty, string.Empty);
            }
            table.AppendChild(tr);
        }

        return table;
    }

    private static void AppendMetaPairCells(TableRow row, string label, string value)
    {
        var labelCell = new TableCell(
            new TableCellProperties(
                new Shading { Val = ShadingPatternValues.Clear, Fill = "F8FAFC" },
                new TableCellMargin(
                    new TopMargin { Width = "60", Type = TableWidthUnitValues.Dxa },
                    new BottomMargin { Width = "60", Type = TableWidthUnitValues.Dxa },
                    new LeftMargin { Width = "100", Type = TableWidthUnitValues.Dxa },
                    new RightMargin { Width = "100", Type = TableWidthUnitValues.Dxa })),
            CreateParagraph(label, fontSizeHalfPoints: "18", bold: true, colorHex: "334155", spaceAfter: "0"));

        var valueCell = new TableCell(
            new TableCellProperties(
                new TableCellMargin(
                    new TopMargin { Width = "60", Type = TableWidthUnitValues.Dxa },
                    new BottomMargin { Width = "60", Type = TableWidthUnitValues.Dxa },
                    new LeftMargin { Width = "100", Type = TableWidthUnitValues.Dxa },
                    new RightMargin { Width = "100", Type = TableWidthUnitValues.Dxa })),
            CreateParagraph(value, fontSizeHalfPoints: "18", bold: false, colorHex: "0F172A", spaceAfter: "0"));

        row.AppendChild(labelCell);
        row.AppendChild(valueCell);
    }

    private static Paragraph CreateParagraph(
        string text,
        string fontSizeHalfPoints,
        bool bold = false,
        string colorHex = "0F172A",
        string spaceBefore = "0",
        string spaceAfter = "80")
    {
        var p = new Paragraph(
            new ParagraphProperties(
                new SpacingBetweenLines { Before = spaceBefore, After = spaceAfter }));
        if (!string.IsNullOrEmpty(text))
        {
            p.AppendChild(CreateRun(text, fontSizeHalfPoints, bold, colorHex));
        }
        return p;
    }

    private static Run CreateRun(string text, string fontSizeHalfPoints, bool bold, string colorHex)
    {
        var rp = new RunProperties(
            new RunFonts { Ascii = "Noto Sans SC", HighAnsi = "Noto Sans SC", EastAsia = "Noto Sans SC" },
            new FontSize { Val = fontSizeHalfPoints },
            new FontSizeComplexScript { Val = fontSizeHalfPoints },
            new Color { Val = colorHex });

        if (bold)
        {
            rp.AppendChild(new Bold());
        }

        var run = new Run(rp);
        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None);
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                run.AppendChild(new Break());
            }
            run.AppendChild(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
        }

        return run;
    }
}
