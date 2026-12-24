using JiuMiCaseBoard.Api.Services.Exports;

namespace JiuMiCaseBoard.Api.Endpoints;

public static class ExportEndpoints
{
    public static RouteGroupBuilder MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{caseId:int}/exports")
            .RequireAuthorization();

        group.MapGet("/ocr-pdf", async (
            int caseId,
            string? lang,
            ExportDataLoader loader,
            ChatOcrPdfExporter exporter,
            CancellationToken ct) =>
        {
            var data = await loader.LoadAsync(caseId, ct);
            if (data is null)
            {
                return Results.NotFound();
            }

            var exportLang = ExportLocalization.ParseLanguage(lang);
            var bytes = await exporter.GenerateAsync(data, exportLang, ct);
            var fileName = $"{data.Case.CaseNo}_ChatOcrEvidence.pdf";
            return Results.File(bytes, "application/pdf", fileName);
        });

        group.MapGet("/ocr-docx", async (
            int caseId,
            string? lang,
            ExportDataLoader loader,
            ChatTranscriptDocxExporter exporter,
            CancellationToken ct) =>
        {
            var data = await loader.LoadAsync(caseId, ct);
            if (data is null)
            {
                return Results.NotFound();
            }

            var exportLang = ExportLocalization.ParseLanguage(lang);
            var bytes = exporter.Generate(data, exportLang);
            var fileName = $"{data.Case.CaseNo}_ChatTranscript.docx";
            return Results.File(
                bytes,
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                fileName);
        });

        group.MapGet("/summary-pdf", async (
            int caseId,
            string? lang,
            ExportDataLoader loader,
            CaseSummaryExporter exporter,
            CancellationToken ct) =>
        {
            var data = await loader.LoadAsync(caseId, ct);
            if (data is null)
            {
                return Results.NotFound();
            }

            var exportLang = ExportLocalization.ParseLanguage(lang);
            var bytes = exporter.GeneratePdf(data, exportLang);
            var fileName = $"{data.Case.CaseNo}_CaseSummary.pdf";
            return Results.File(bytes, "application/pdf", fileName);
        });

        group.MapGet("/bundle.zip", async (
            int caseId,
            string? lang,
            ExportDataLoader loader,
            CaseBundleZipExporter exporter,
            CancellationToken ct) =>
        {
            var data = await loader.LoadAsync(caseId, ct);
            if (data is null)
            {
                return Results.NotFound();
            }

            var exportLang = ExportLocalization.ParseLanguage(lang);
            var bytes = await exporter.GenerateAsync(data, exportLang, ct);
            var fileName = $"{data.Case.CaseNo}_CaseBundle.zip";
            return Results.File(bytes, "application/zip", fileName);
        });

        return group;
    }
}
