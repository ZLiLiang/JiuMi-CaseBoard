using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Options;
using JiuMiCaseBoard.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace JiuMiCaseBoard.Tests;

public class RapidOcrNetSmokeTests
{
    [Fact]
    public async Task RapidOcrNetEngine_RecognizesChineseAndEnglishTextFromSyntheticWeChatScreenshot()
    {
        var tempPng = Path.Combine(Path.GetTempPath(), $"wechat-smoke-{Guid.NewGuid():N}.png");
        try
        {
            RenderSyntheticWeChatPng(tempPng);

            using var engine = new RapidOcrNetEngine(
                Microsoft.Extensions.Options.Options.Create(new OcrOptions()),
                NullLogger<RapidOcrNetEngine>.Instance);

            var result = await engine.RecognizeAsync(tempPng);

            Assert.Equal(800, result.ImageWidth);
            Assert.Equal(1000, result.ImageHeight);
            Assert.NotEmpty(result.Blocks);

            var combined = string.Join(" ", result.Blocks.Select(b => b.Text));
            Assert.Contains("绩效", combined);
            Assert.Contains("HR", combined, StringComparison.OrdinalIgnoreCase);

            var clustered = ChatBubbleClusterer.Cluster(result);
            Assert.NotEmpty(clustered);
            Assert.Contains(clustered, m => m.SpeakerRole == SpeakerRole.Employee);
            Assert.Contains(clustered, m => m.SpeakerRole == SpeakerRole.HR);
        }
        finally
        {
            if (File.Exists(tempPng))
            {
                File.Delete(tempPng);
            }
        }
    }

    private static void RenderSyntheticWeChatPng(string outputPath)
    {
        using var surface = SKSurface.Create(new SKImageInfo(800, 1000));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0xED, 0xED, 0xED));

        using var typeface = LoadCjkTypeface();
        using var textFont = new SKFont(typeface, 28);
        using var timeFont = new SKFont(typeface, 22);
        using var textPaint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var timePaint = new SKPaint { Color = new SKColor(0x66, 0x66, 0x66), IsAntialias = true };

        // Top status bar noise (should be filtered by clusterer)
        canvas.DrawText("09:41", 30, 32, timeFont, timePaint);

        // Centered timestamp
        canvas.DrawText("2026年3月12日 14:30", 285, 140, timeFont, timePaint);

        // Left bubble (Employee - white bubble)
        using var whiteBubble = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(80, 190, 560, 270), 12, 12), whiteBubble);
        canvas.DrawText("关于绩效考核结果我有异议", 105, 240, textFont, textPaint);

        // Right bubble (HR - WeChat green bubble)
        using var greenBubble = new SKPaint { Color = new SKColor(0x95, 0xEC, 0x69), IsAntialias = true };
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(260, 340, 730, 420), 12, 12), greenBubble);
        canvas.DrawText("好的 HR明天上午沟通方案", 285, 390, textFont, textPaint);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.OpenWrite(outputPath);
        data.SaveTo(fs);
    }

    private static SKTypeface LoadCjkTypeface()
    {
        string[] candidatePaths =
        [
            "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
            "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc"
        ];

        foreach (var path in candidatePaths)
        {
            if (File.Exists(path))
            {
                var tf = SKTypeface.FromFile(path);
                if (tf is not null)
                {
                    return tf;
                }
            }
        }

        return SKTypeface.Default;
    }
}
