using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Domain;

namespace JiuMiCaseBoard.Api.Services;

public sealed record NormalizedBbox(
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("w")] double W,
    [property: JsonPropertyName("h")] double H);

public sealed record ClusteredChatMessage(
    int SequenceNo,
    SpeakerRole SpeakerRole,
    string? MessageTimeText,
    string TextContent,
    double Confidence,
    string BboxJson);

public static partial class ChatBubbleClusterer
{
    private const double TopStatusBarCutoff = 0.055;
    private const double BottomInputBarCutoff = 0.92;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [GeneratedRegex(
        @"^(?:(?:今天|昨天|前天|星期[一二三四五六日天]|周[一二三四五六日天]|Yesterday|Today|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday)\s*)?(?:(?:20\d{2}[年\-/\.]\s*\d{1,2}[月\-/\.]\s*\d{1,2}日?|\d{1,2}[月\-/\.]\d{1,2}日?)\s*)?(?:(?:上午|下午|晚上|凌晨|中午|AM|PM|am|pm)\s*)?\d{1,2}:\d{2}(?::\d{2})?(?:\s*(?:AM|PM|am|pm))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(
        @"(你已添加了|撤回了一条消息|recalled a message|以上是打招呼的内容|以下为新消息|开启了朋友验证|已成为好友|邀请.*加入了群聊|修改群名为|拍了拍)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SystemNoticeRegex();

    private sealed record NormalizedLine(
        string Text,
        double Confidence,
        double X1,
        double Y1,
        double X2,
        double Y2)
    {
        public double Width => Math.Max(0, X2 - X1);
        public double Height => Math.Max(0, Y2 - Y1);
        public double CenterX => (X1 + X2) / 2.0;
        public double CenterY => (Y1 + Y2) / 2.0;
    }

    public static IReadOnlyList<ClusteredChatMessage> Cluster(OcrEngineResult result)
    {
        if (result.ImageWidth <= 0 || result.ImageHeight <= 0 || result.Blocks.Count == 0)
        {
            return [];
        }

        var lines = new List<NormalizedLine>();
        foreach (var block in result.Blocks)
        {
            var trimmed = block.Text?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || block.BoxPoints.Count == 0)
            {
                continue;
            }

            var minX = block.BoxPoints.Min(p => p.X);
            var maxX = block.BoxPoints.Max(p => p.X);
            var minY = block.BoxPoints.Min(p => p.Y);
            var maxY = block.BoxPoints.Max(p => p.Y);

            var x1 = Math.Clamp((double)minX / result.ImageWidth, 0.0, 1.0);
            var x2 = Math.Clamp((double)maxX / result.ImageWidth, 0.0, 1.0);
            var y1 = Math.Clamp((double)minY / result.ImageHeight, 0.0, 1.0);
            var y2 = Math.Clamp((double)maxY / result.ImageHeight, 0.0, 1.0);

            if (x2 <= x1 || y2 <= y1)
            {
                continue;
            }

            // Filter top phone status bar & bottom chat input bar noise
            if (y1 < TopStatusBarCutoff || y2 > BottomInputBarCutoff)
            {
                continue;
            }

            lines.Add(new NormalizedLine(trimmed, Math.Clamp(block.Confidence, 0.0, 1.0), x1, y1, x2, y2));
        }

        if (lines.Count == 0)
        {
            return [];
        }

        // Sort top-to-bottom, then left-to-right
        lines.Sort((a, b) =>
        {
            var yDiff = a.Y1.CompareTo(b.Y1);
            return Math.Abs(a.Y1 - b.Y1) < 0.006 ? a.X1.CompareTo(b.X1) : yDiff;
        });

        var clusters = new List<(SpeakerRole Role, List<NormalizedLine> Lines)>();

        foreach (var line in lines)
        {
            var role = ClassifyLine(line);

            if (role is SpeakerRole.Timestamp or SpeakerRole.System)
            {
                clusters.Add((role, [line]));
                continue;
            }

            if (clusters.Count > 0 && clusters[^1].Role == role && CanMergeIntoBubble(clusters[^1].Lines, line, role))
            {
                clusters[^1].Lines.Add(line);
            }
            else
            {
                clusters.Add((role, [line]));
            }
        }

        var output = new List<ClusteredChatMessage>(clusters.Count);
        for (var i = 0; i < clusters.Count; i++)
        {
            var (role, group) = clusters[i];
            var text = string.Join('\n', group.Select(l => l.Text));
            var avgConfidence = Math.Round(group.Average(l => l.Confidence), 4);

            var minX = group.Min(l => l.X1);
            var minY = group.Min(l => l.Y1);
            var maxX = group.Max(l => l.X2);
            var maxY = group.Max(l => l.Y2);

            var bbox = new NormalizedBbox(
                Math.Round(minX, 4),
                Math.Round(minY, 4),
                Math.Round(maxX - minX, 4),
                Math.Round(maxY - minY, 4));

            var bboxJson = JsonSerializer.Serialize(bbox, JsonOptions);
            var timeText = role == SpeakerRole.Timestamp ? text : null;

            output.Add(new ClusteredChatMessage(
                SequenceNo: i + 1,
                SpeakerRole: role,
                MessageTimeText: timeText,
                TextContent: text,
                Confidence: avgConfidence,
                BboxJson: bboxJson));
        }

        return output;
    }

    private static SpeakerRole ClassifyLine(NormalizedLine line)
    {
        var isHorizontallyCentered = Math.Abs(line.CenterX - 0.5) <= 0.14;

        if (isHorizontallyCentered && TimestampRegex().IsMatch(line.Text))
        {
            return SpeakerRole.Timestamp;
        }

        if (isHorizontallyCentered && SystemNoticeRegex().IsMatch(line.Text))
        {
            return SpeakerRole.System;
        }

        // Right-aligned chat bubbles belong to HR (the screenshot taker in WeChat/WeCom)
        if (line.CenterX > 0.52 || (line.X2 > 0.78 && line.X1 > 0.25))
        {
            return SpeakerRole.HR;
        }

        return SpeakerRole.Employee;
    }

    private static bool CanMergeIntoBubble(
        List<NormalizedLine> existing,
        NormalizedLine candidate,
        SpeakerRole role)
    {
        var prev = existing[^1];
        var avgLineHeight = existing.Average(l => l.Height);
        var verticalGap = candidate.Y1 - prev.Y2;

        // Vertical gap must be small relative to line height (same bubble wrapping)
        var maxVerticalGap = Math.Max(avgLineHeight * 1.15, 0.022);
        if (verticalGap < -avgLineHeight * 0.6 || verticalGap > maxVerticalGap)
        {
            return false;
        }

        // Horizontal alignment check: lines in the same bubble share left edge (Employee) or right/left column (HR)
        if (role == SpeakerRole.Employee)
        {
            var groupMinX = existing.Min(l => l.X1);
            return Math.Abs(candidate.X1 - groupMinX) <= 0.10;
        }

        // For HR right-aligned bubbles, lines share right edge or left edge within bubble column
        var groupMaxX = existing.Max(l => l.X2);
        var groupLeftX = existing.Min(l => l.X1);
        return Math.Abs(candidate.X2 - groupMaxX) <= 0.12 || Math.Abs(candidate.X1 - groupLeftX) <= 0.12;
    }
}
