using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Services;

namespace JiuMiCaseBoard.Tests;

public class SeveranceCalculatorUnitTests
{
    private static SeveranceCalculationInput MakeInput(
        decimal monthlyWage = 20000m,
        decimal tenureYears = 3m,
        SeveranceMode mode = SeveranceMode.N,
        decimal? customMultiplier = null,
        TenureRoundingRule roundingRule = TenureRoundingRule.StatutoryHalfYear,
        decimal wageCap = 36000m,
        bool applyWageCap = true,
        bool applyTwelveYearCap = true,
        bool applyNoticePayCap = false,
        decimal customAdjustment = 0m,
        string? adjustmentNote = null) =>
        new(
            monthlyWage,
            tenureYears,
            mode,
            customMultiplier,
            roundingRule,
            wageCap,
            applyWageCap,
            applyTwelveYearCap,
            applyNoticePayCap,
            customAdjustment,
            adjustmentNote);

    [Theory]
    [InlineData(0.00, 0.0)]
    [InlineData(0.01, 0.5)]
    [InlineData(0.49, 0.5)]
    [InlineData(0.50, 1.0)]
    [InlineData(0.99, 1.0)]
    [InlineData(1.00, 1.0)]
    [InlineData(1.01, 1.5)]
    [InlineData(2.49, 2.5)]
    [InlineData(2.50, 3.0)]
    [InlineData(5.99, 6.0)]
    public void StatutoryHalfYear_Rounding_HandlesAllBoundaries(double rawTenure, double expectedRounded)
    {
        var input = MakeInput(
            monthlyWage: 10000m,
            tenureYears: (decimal)rawTenure,
            roundingRule: TenureRoundingRule.StatutoryHalfYear,
            applyTwelveYearCap: false);

        var result = SeveranceCalculator.Calculate(input);

        Assert.Equal((decimal)expectedRounded, result.RoundedTenure);
        Assert.Equal((decimal)expectedRounded, result.EffectiveTenureN);
        Assert.Equal((decimal)expectedRounded * 10000m, result.StatutorySeverance);
        Assert.Equal((decimal)expectedRounded * 10000m, result.GrandTotal);
    }

    [Theory]
    [InlineData(0.49, 0.49)]
    [InlineData(2.345, 2.35)]
    [InlineData(3.00, 3.00)]
    public void Exact_Rounding_PreservesTenureToTwoDecimals(double rawTenure, double expectedRounded)
    {
        var input = MakeInput(
            monthlyWage: 10000m,
            tenureYears: (decimal)rawTenure,
            roundingRule: TenureRoundingRule.Exact,
            applyTwelveYearCap: false);

        var result = SeveranceCalculator.Calculate(input);

        Assert.Equal((decimal)expectedRounded, result.RoundedTenure);
        Assert.Equal((decimal)expectedRounded, result.EffectiveTenureN);
    }

    [Theory]
    [InlineData(0.00, 0)]
    [InlineData(0.01, 1)]
    [InlineData(0.49, 1)]
    [InlineData(1.00, 1)]
    [InlineData(2.01, 3)]
    public void Ceiling_Rounding_RoundsUpAnyPositiveFraction(double rawTenure, double expectedRounded)
    {
        var input = MakeInput(
            monthlyWage: 10000m,
            tenureYears: (decimal)rawTenure,
            roundingRule: TenureRoundingRule.Ceiling,
            applyTwelveYearCap: false);

        var result = SeveranceCalculator.Calculate(input);

        Assert.Equal((decimal)expectedRounded, result.RoundedTenure);
        Assert.Equal((decimal)expectedRounded, result.EffectiveTenureN);
    }

    [Fact]
    public void DualCaps_WageCapAndTwelveYearCap_ToggleIndependently()
    {
        // Both caps ON: wage 50000 -> 36000, tenure 15 -> 12
        var bothOn = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 50000m,
            tenureYears: 15m,
            mode: SeveranceMode.N,
            wageCap: 36000m,
            applyWageCap: true,
            applyTwelveYearCap: true));

        Assert.True(bothOn.WageCapApplied);
        Assert.Equal(36000m, bothOn.EffectiveBaseWage);
        Assert.True(bothOn.TwelveYearCapApplied);
        Assert.Equal(12m, bothOn.EffectiveTenureN);
        Assert.Equal(432000m, bothOn.StatutorySeverance);
        Assert.Equal(432000m, bothOn.GrandTotal);

        // Wage cap OFF, 12-year cap ON: wage 50000, tenure 12
        var onlyTwelveYear = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 50000m,
            tenureYears: 15m,
            mode: SeveranceMode.N,
            wageCap: 36000m,
            applyWageCap: false,
            applyTwelveYearCap: true));

        Assert.False(onlyTwelveYear.WageCapApplied);
        Assert.Equal(50000m, onlyTwelveYear.EffectiveBaseWage);
        Assert.True(onlyTwelveYear.TwelveYearCapApplied);
        Assert.Equal(12m, onlyTwelveYear.EffectiveTenureN);
        Assert.Equal(600000m, onlyTwelveYear.GrandTotal);

        // Wage cap ON, 12-year cap OFF: wage 36000, tenure 15
        var onlyWageCap = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 50000m,
            tenureYears: 15m,
            mode: SeveranceMode.N,
            wageCap: 36000m,
            applyWageCap: true,
            applyTwelveYearCap: false));

        Assert.True(onlyWageCap.WageCapApplied);
        Assert.Equal(36000m, onlyWageCap.EffectiveBaseWage);
        Assert.False(onlyWageCap.TwelveYearCapApplied);
        Assert.Equal(15m, onlyWageCap.EffectiveTenureN);
        Assert.Equal(540000m, onlyWageCap.GrandTotal);
    }

    [Fact]
    public void NPlusOne_NoticePayCapToggle_ControlsPlusOneBaseWage()
    {
        // High earner: 50,000/mo, 3.5 years (rounds to 4.0), 3x cap 36,000
        // With ApplyNoticePayCap = false: statutory = 36,000 * 4 = 144,000; noticePay = 50,000; total = 194,000
        var uncappedNotice = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 50000m,
            tenureYears: 3.5m,
            mode: SeveranceMode.NPlusOne,
            wageCap: 36000m,
            applyWageCap: true,
            applyTwelveYearCap: true,
            applyNoticePayCap: false));

        Assert.Equal(144000m, uncappedNotice.StatutorySeverance);
        Assert.False(uncappedNotice.NoticePayCapApplied);
        Assert.Equal(50000m, uncappedNotice.NoticePayBaseWage);
        Assert.Equal(50000m, uncappedNotice.NoticePay);
        Assert.Equal(194000m, uncappedNotice.GrandTotal);

        // With ApplyNoticePayCap = true: statutory = 144,000; noticePay = 36,000; total = 180,000
        var cappedNotice = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 50000m,
            tenureYears: 3.5m,
            mode: SeveranceMode.NPlusOne,
            wageCap: 36000m,
            applyWageCap: true,
            applyTwelveYearCap: true,
            applyNoticePayCap: true));

        Assert.Equal(144000m, cappedNotice.StatutorySeverance);
        Assert.True(cappedNotice.NoticePayCapApplied);
        Assert.Equal(36000m, cappedNotice.NoticePayBaseWage);
        Assert.Equal(36000m, cappedNotice.NoticePay);
        Assert.Equal(180000m, cappedNotice.GrandTotal);
    }

    [Theory]
    [InlineData(SeveranceMode.N, null, 1.0, 60000, 0, 60000)]
    [InlineData(SeveranceMode.NPlusOne, null, 1.0, 60000, 20000, 80000)]
    [InlineData(SeveranceMode.TwoN, null, 2.0, 120000, 0, 120000)]
    [InlineData(SeveranceMode.Custom, 1.5, 1.5, 90000, 0, 90000)]
    public void Modes_ApplyExpectedMultipliersAndNoticePay(
        SeveranceMode mode,
        double? customMult,
        double expectedMult,
        double expectedStatutory,
        double expectedNotice,
        double expectedTotal)
    {
        var result = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 20000m,
            tenureYears: 3m,
            mode: mode,
            customMultiplier: customMult.HasValue ? (decimal)customMult.Value : null));

        Assert.Equal((decimal)expectedMult, result.Multiplier);
        Assert.Equal((decimal)expectedStatutory, result.StatutorySeverance);
        Assert.Equal((decimal)expectedNotice, result.NoticePay);
        Assert.Equal((decimal)expectedTotal, result.GrandTotal);
    }

    [Theory]
    [InlineData(5000, "Retention bonus", 65000)]
    [InlineData(-3500.50, "Unpaid equipment deduction", 56499.50)]
    public void CustomAdjustment_PositiveAndNegative_ReflectedInTotalAndBreakdown(
        double adjustment,
        string note,
        double expectedTotal)
    {
        var result = SeveranceCalculator.Calculate(MakeInput(
            monthlyWage: 20000m,
            tenureYears: 3m,
            mode: SeveranceMode.N,
            customAdjustment: (decimal)adjustment,
            adjustmentNote: note));

        Assert.Equal((decimal)adjustment, result.CustomAdjustment);
        Assert.Equal(note, result.AdjustmentNote);
        Assert.Equal((decimal)expectedTotal, result.GrandTotal);
        Assert.Contains(result.BreakdownItems, item => item.Key == "customAdjustment" && item.Amount == (decimal)adjustment);
    }

    [Fact]
    public void InvalidInputs_ThrowArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SeveranceCalculator.Calculate(MakeInput(monthlyWage: -1m)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SeveranceCalculator.Calculate(MakeInput(tenureYears: -0.5m)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SeveranceCalculator.Calculate(MakeInput(mode: SeveranceMode.Custom, customMultiplier: -1m)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SeveranceCalculator.Calculate(MakeInput(wageCap: -100m)));
    }
}
