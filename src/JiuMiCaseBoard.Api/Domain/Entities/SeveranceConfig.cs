namespace JiuMiCaseBoard.Api.Domain.Entities;

public sealed class SeveranceConfig
{
    public int Id { get; set; }
    public decimal LocalThreeTimesAvgWageCap { get; set; } = 36000m;
    public TenureRoundingRule DefaultRoundingRule { get; set; } = TenureRoundingRule.StatutoryHalfYear;
    public bool DefaultApplyWageCap { get; set; } = true;
    public bool DefaultApplyTwelveYearCap { get; set; } = true;
    public bool DefaultApplyNoticePayCap { get; set; } = false;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
