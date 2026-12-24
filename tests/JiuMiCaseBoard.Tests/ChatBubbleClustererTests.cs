using System.Text.Json;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Services;

namespace JiuMiCaseBoard.Tests;

public class ChatBubbleClustererTests
{
    private const int Width = 1000;
    private const int Height = 2000;

    private static OcrTextBlock Block(string text, double x, double y, double w, double h, float confidence = 0.95f)
    {
        int x1 = (int)Math.Round(x * Width);
        int y1 = (int)Math.Round(y * Height);
        int x2 = (int)Math.Round((x + w) * Width);
        int y2 = (int)Math.Round((y + h) * Height);

        return new OcrTextBlock(
            text,
            [
                new OcrPoint(x1, y1),
                new OcrPoint(x2, y1),
                new OcrPoint(x2, y2),
                new OcrPoint(x1, y2)
            ],
            confidence);
    }

    [Fact]
    public void Cluster_FiltersTopStatusBarAndBottomInputBarNoise()
    {
        var input = new OcrEngineResult(Width, Height,
        [
            Block("09:41", 0.05, 0.015, 0.12, 0.02),
            Block("5G 100%", 0.80, 0.015, 0.15, 0.02),
            Block("您好，请问赔偿方案何时确认？", 0.14, 0.25, 0.50, 0.03),
            Block("按住 说话", 0.30, 0.94, 0.40, 0.03)
        ]);

        var messages = ChatBubbleClusterer.Cluster(input);

        Assert.Single(messages);
        Assert.Equal(SpeakerRole.Employee, messages[0].SpeakerRole);
        Assert.Equal("您好，请问赔偿方案何时确认？", messages[0].TextContent);
    }

    [Fact]
    public void Cluster_MergesMultiLineBubbleIntoSingleMessageWithUnionBbox()
    {
        var input = new OcrEngineResult(Width, Height,
        [
            Block("关于上次绩效沟通记录，", 0.15, 0.20, 0.48, 0.028, 0.92f),
            Block("我这边希望补充说明两点情况。", 0.15, 0.232, 0.55, 0.028, 0.96f),
            // Separate bubble further down on the same side
            Block("另外请发我一份书面通知。", 0.15, 0.34, 0.45, 0.028, 0.90f)
        ]);

        var messages = ChatBubbleClusterer.Cluster(input);

        Assert.Equal(2, messages.Count);

        var first = messages[0];
        Assert.Equal(SpeakerRole.Employee, first.SpeakerRole);
        Assert.Equal("关于上次绩效沟通记录，\n我这边希望补充说明两点情况。", first.TextContent);
        Assert.Equal(0.94, first.Confidence, precision: 2);

        var bbox = JsonSerializer.Deserialize<NormalizedBbox>(first.BboxJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        Assert.NotNull(bbox);
        Assert.InRange(bbox!.X, 0.149, 0.151);
        Assert.InRange(bbox.Y, 0.199, 0.201);
        Assert.InRange(bbox.W, 0.549, 0.551);
        Assert.InRange(bbox.H, 0.059, 0.061);

        Assert.Equal("另外请发我一份书面通知。", messages[1].TextContent);
    }

    [Fact]
    public void Cluster_InfersHrRightAndEmployeeLeftByXAxisGeometry()
    {
        var input = new OcrEngineResult(Width, Height,
        [
            Block("收到，我先核对一下考勤记录。", 0.14, 0.20, 0.50, 0.03),
            Block("好的，我们明天上午十点", 0.36, 0.30, 0.50, 0.028),
            Block("在三楼会议室沟通方案。", 0.38, 0.332, 0.48, 0.028)
        ]);

        var messages = ChatBubbleClusterer.Cluster(input);

        Assert.Equal(2, messages.Count);
        Assert.Equal(SpeakerRole.Employee, messages[0].SpeakerRole);
        Assert.Equal(SpeakerRole.HR, messages[1].SpeakerRole);
        Assert.Contains("三楼会议室沟通方案", messages[1].TextContent);
    }

    [Theory]
    [InlineData("昨天 14:30")]
    [InlineData("2026年3月12日 09:15")]
    [InlineData("10:24")]
    [InlineData("2026-03-12 14:30")]
    [InlineData("Yesterday 14:30")]
    [InlineData("上午 9:30")]
    [InlineData("下午 3:15")]
    public void Cluster_DetectsCenteredTimestampBars(string timestampText)
    {
        var input = new OcrEngineResult(Width, Height,
        [
            Block(timestampText, 0.35, 0.15, 0.30, 0.022)
        ]);

        var messages = ChatBubbleClusterer.Cluster(input);

        Assert.Single(messages);
        Assert.Equal(SpeakerRole.Timestamp, messages[0].SpeakerRole);
        Assert.Equal(timestampText, messages[0].MessageTimeText);
        Assert.Equal(timestampText, messages[0].TextContent);
    }

    [Theory]
    [InlineData("你已添加了张伟，现在可以开始聊天了。")]
    [InlineData("对方撤回了一条消息")]
    [InlineData("You recalled a message")]
    public void Cluster_DetectsCenteredSystemNotices(string noticeText)
    {
        var input = new OcrEngineResult(Width, Height,
        [
            Block(noticeText, 0.20, 0.16, 0.60, 0.024)
        ]);

        var messages = ChatBubbleClusterer.Cluster(input);

        Assert.Single(messages);
        Assert.Equal(SpeakerRole.System, messages[0].SpeakerRole);
        Assert.Equal(noticeText, messages[0].TextContent);
    }
}
