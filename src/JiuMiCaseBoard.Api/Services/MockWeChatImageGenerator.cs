using System.Globalization;
using System.Text.Json;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Services.Exports;
using SkiaSharp;

namespace JiuMiCaseBoard.Api.Services;

public sealed record MockChatBubble(
    SpeakerRole SpeakerRole,
    string? MessageTimeText,
    string TextContent,
    string BboxJson,
    double Confidence);

public sealed record GeneratedMockScreenshot(
    string FileName,
    byte[] PngBytes,
    IReadOnlyList<MockChatBubble> Bubbles);

public sealed class MockWeChatImageGenerator(PdfFontProvider fontProvider)
{
    private const int CanvasWidth = 750;
    private const int CanvasHeight = 1200;

    private sealed record ScriptedMessage(SpeakerRole Role, string Text, string? TimeText = null);

    public IReadOnlyList<GeneratedMockScreenshot> GenerateDemoWeChatScreenshots()
    {
        return
        [
            RenderConversation(
                "wechat_demo_01_attendance_notice.png",
                "陈晨 (R&D · 演示)",
                [
                    new(SpeakerRole.Timestamp, "2026年03月10日 09:42", "2026年03月10日 09:42"),
                    new(SpeakerRole.HR, "陈晨你好，系统核查到你 3 月份存在 3 次未打卡及提前离岗记录，麻烦今天下午 14:00 到 3 楼会议室核实一下情况。"),
                    new(SpeakerRole.Employee, "收到，那几天我是在处理线上版本紧急修复，部分外出对接没有及时在系统补卡。"),
                    new(SpeakerRole.HR, "理解，请把对应的工作沟通记录和补卡说明一并带来，我们会如实记录在调查纪要中。")
                ]),
            RenderConversation(
                "wechat_demo_02_interview_followup.png",
                "陈晨 (R&D · 演示)",
                [
                    new(SpeakerRole.Timestamp, "2026年03月12日 15:18", "2026年03月12日 15:18"),
                    new(SpeakerRole.Employee, "今天面谈纪要我已看过，关于绩效考核权重和加班调休的计算方式我仍有异议，希望能书面复核。"),
                    new(SpeakerRole.HR, "好的，你的书面异议已经登记。HR 与研发负责人将在 3 个工作日内完成复核，并同步协商方案。"),
                    new(SpeakerRole.Employee, "谢谢，如后续进入协商解除流程，也请一并提供法定补偿核算明细。")
                ]),
            RenderConversation(
                "wechat_demo_03_document_confirmation.png",
                "陈晨 (R&D · 演示)",
                [
                    new(SpeakerRole.Timestamp, "2026年03月15日 11:05", "2026年03月15日 11:05"),
                    new(SpeakerRole.HR, "复核结果和初步协商方案已发至你公司邮箱，请在关键截止日前反馈确认意见。"),
                    new(SpeakerRole.Employee, "邮件已查收，我这两天仔细核对下补偿测算，周三前给你明确答复。"),
                    new(SpeakerRole.HR, "好的，保持沟通。如有任何疑问可随时联系员工关系团队。")
                ])
        ];
    }

    private GeneratedMockScreenshot RenderConversation(
        string fileName,
        string headerTitle,
        IReadOnlyList<ScriptedMessage> messages)
    {
        using var surface = SKSurface.Create(new SKImageInfo(CanvasWidth, CanvasHeight));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0xED, 0xED, 0xED));

        var typeface = fontProvider.Typeface;
        using var statusFont = new SKFont(typeface, 20);
        using var headerFont = new SKFont(typeface, 28);
        using var timeFont = new SKFont(typeface, 21);
        using var textFont = new SKFont(typeface, 26);
        using var avatarFont = new SKFont(typeface, 20);

        using var darkTextPaint = new SKPaint { Color = new SKColor(0x19, 0x19, 0x19), IsAntialias = true };
        using var mutedTextPaint = new SKPaint { Color = new SKColor(0x75, 0x75, 0x75), IsAntialias = true };
        using var navBgPaint = new SKPaint { Color = new SKColor(0xF7, 0xF7, 0xF7), IsAntialias = true };
        using var borderPaint = new SKPaint { Color = new SKColor(0xDC, 0xDC, 0xDC), StrokeWidth = 1.5f, IsAntialias = true };
        using var whiteBubblePaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var greenBubblePaint = new SKPaint { Color = new SKColor(0x95, 0xEC, 0x69), IsAntialias = true };
        using var empAvatarPaint = new SKPaint { Color = new SKColor(0x64, 0x74, 0x8B), IsAntialias = true };
        using var hrAvatarPaint = new SKPaint { Color = new SKColor(0x25, 0x63, 0xEB), IsAntialias = true };
        using var whiteTextPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };

        // Top phone status bar + WeChat header bar
        canvas.DrawRect(0, 0, CanvasWidth, 118, navBgPaint);
        canvas.DrawText("09:41", 28, 34, statusFont, darkTextPaint);
        canvas.DrawText("5G  100%", CanvasWidth - 138, 34, statusFont, darkTextPaint);
        canvas.DrawText("<", 28, 92, headerFont, darkTextPaint);
        var headerWidth = headerFont.MeasureText(headerTitle);
        canvas.DrawText(headerTitle, (CanvasWidth - headerWidth) / 2f, 92, headerFont, darkTextPaint);
        canvas.DrawLine(0, 118, CanvasWidth, 118, borderPaint);

        var bubbles = new List<MockChatBubble>();
        float cursorY = 160f;

        foreach (var msg in messages)
        {
            if (msg.Role == SpeakerRole.Timestamp)
            {
                var tw = timeFont.MeasureText(msg.Text);
                var pillW = tw + 36f;
                var pillH = 38f;
                var pillX = (CanvasWidth - pillW) / 2f;
                var pillY = cursorY;

                using var pillPaint = new SKPaint { Color = new SKColor(0xDA, 0xDA, 0xDA), IsAntialias = true };
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(pillX, pillY, pillX + pillW, pillY + pillH), 8, 8), pillPaint);
                canvas.DrawText(msg.Text, pillX + 18f, pillY + 26f, timeFont, mutedTextPaint);

                bubbles.Add(new MockChatBubble(
                    SpeakerRole.Timestamp,
                    msg.TimeText ?? msg.Text,
                    msg.Text,
                    NormalizeBbox(pillX, pillY, pillW, pillH),
                    0.99));

                cursorY += pillH + 34f;
                continue;
            }

            const float maxBubbleTextWidth = 430f;
            const float padX = 22f;
            const float padY = 18f;
            const float lineHeight = 36f;
            const float avatarSize = 64f;
            const float marginX = 24f;
            const float gapAvatar = 16f;

            var lines = WrapText(msg.Text, textFont, maxBubbleTextWidth);
            var widestLine = lines.Max(l => textFont.MeasureText(l));
            var bubbleW = Math.Clamp(widestLine + padX * 2f, 120f, maxBubbleTextWidth + padX * 2f);
            var bubbleH = lines.Count * lineHeight + padY * 2f - 6f;

            var isHr = msg.Role == SpeakerRole.HR;
            float avatarX = isHr ? CanvasWidth - marginX - avatarSize : marginX;
            float bubbleX = isHr
                ? avatarX - gapAvatar - bubbleW
                : avatarX + avatarSize + gapAvatar;
            float bubbleY = cursorY;

            // Draw avatar
            var avatarRect = new SKRect(avatarX, bubbleY, avatarX + avatarSize, bubbleY + avatarSize);
            canvas.DrawRoundRect(new SKRoundRect(avatarRect, 10, 10), isHr ? hrAvatarPaint : empAvatarPaint);
            var avatarLabel = isHr ? "HR" : "员";
            var alw = avatarFont.MeasureText(avatarLabel);
            canvas.DrawText(avatarLabel, avatarX + (avatarSize - alw) / 2f, bubbleY + 39f, avatarFont, whiteTextPaint);

            // Draw bubble
            var bubbleRect = new SKRect(bubbleX, bubbleY, bubbleX + bubbleW, bubbleY + bubbleH);
            canvas.DrawRoundRect(new SKRoundRect(bubbleRect, 12, 12), isHr ? greenBubblePaint : whiteBubblePaint);

            // Draw wrapped text
            float textY = bubbleY + padY + 24f;
            foreach (var line in lines)
            {
                canvas.DrawText(line, bubbleX + padX, textY, textFont, darkTextPaint);
                textY += lineHeight;
            }

            bubbles.Add(new MockChatBubble(
                msg.Role,
                null,
                msg.Text,
                NormalizeBbox(bubbleX, bubbleY, bubbleW, bubbleH),
                0.97));

            cursorY += Math.Max(bubbleH, avatarSize) + 34f;
        }

        // Bottom WeChat input bar
        canvas.DrawRect(0, CanvasHeight - 96, CanvasWidth, 96, navBgPaint);
        canvas.DrawLine(0, CanvasHeight - 96, CanvasWidth, CanvasHeight - 96, borderPaint);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(86, CanvasHeight - 78, CanvasWidth - 130, CanvasHeight - 20), 8, 8), whiteBubblePaint);
        canvas.DrawText("演示合成截图 · 离线可验证", 110, CanvasHeight - 40, statusFont, mutedTextPaint);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new GeneratedMockScreenshot(fileName, data.ToArray(), bubbles);
    }

    private static List<string> WrapText(string text, SKFont font, float maxWidth)
    {
        var lines = new List<string>();
        var current = string.Empty;

        foreach (var ch in text)
        {
            var candidate = current + ch;
            if (current.Length > 0 && font.MeasureText(candidate) > maxWidth)
            {
                lines.Add(current);
                current = ch.ToString();
            }
            else
            {
                current = candidate;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines.Count > 0 ? lines : [text];
    }

    private static string NormalizeBbox(float x, float y, float w, float h)
    {
        var box = new
        {
            x = Math.Round(Math.Clamp(x / CanvasWidth, 0f, 1f), 4),
            y = Math.Round(Math.Clamp(y / CanvasHeight, 0f, 1f), 4),
            w = Math.Round(Math.Clamp(w / CanvasWidth, 0f, 1f), 4),
            h = Math.Round(Math.Clamp(h / CanvasHeight, 0f, 1f), 4)
        };
        return JsonSerializer.Serialize(box);
    }
}
