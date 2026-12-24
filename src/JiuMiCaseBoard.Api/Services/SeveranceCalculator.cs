using System.Globalization;
using JiuMiCaseBoard.Api.Domain;

namespace JiuMiCaseBoard.Api.Services;

public sealed record SeveranceCalculationInput(
    decimal MonthlyWage,
    decimal TenureYears,
    SeveranceMode Mode,
    decimal? CustomMultiplier,
    TenureRoundingRule RoundingRule,
    decimal ThreeTimesAvgWageCap,
    bool ApplyWageCap,
    bool ApplyTwelveYearCap,
    bool ApplyNoticePayCap,
    decimal CustomAdjustment,
    string? AdjustmentNote);

public sealed record SeveranceBreakdownItem(
    string Key,
    string Formula,
    decimal Amount);

public sealed record SeveranceCalculationResult(
    decimal RawMonthlyWage,
    decimal EffectiveBaseWage,
    bool WageCapApplied,
    decimal ThreeTimesAvgWageCap,
    decimal RawTenureYears,
    decimal RoundedTenure,
    decimal EffectiveTenureN,
    bool TwelveYearCapApplied,
    SeveranceMode Mode,
    decimal Multiplier,
    decimal StatutorySeverance,
    decimal NoticePayBaseWage,
    bool NoticePayCapApplied,
    decimal NoticePay,
    decimal CustomAdjustment,
    string? AdjustmentNote,
    decimal GrandTotal,
    IReadOnlyList<SeveranceBreakdownItem> BreakdownItems);

public sealed record SeveranceSnapshot(
    SeveranceCalculationInput Input,
    SeveranceCalculationResult Result,
    DateTimeOffset CalculatedAt);

public static class SeveranceCalculator
{
    public const decimal TwelveYearCapLimit = 12m;

    public static SeveranceCalculationResult Calculate(SeveranceCalculationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.MonthlyWage < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(input.MonthlyWage), "MonthlyWage must be non-negative.");
        }

        if (input.TenureYears < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(input.TenureYears), "TenureYears must be non-negative.");
        }

        if (input.ThreeTimesAvgWageCap < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(input.ThreeTimesAvgWageCap), "ThreeTimesAvgWageCap must be non-negative.");
        }

        if (input.Mode == SeveranceMode.Custom && (!input.CustomMultiplier.HasValue || input.CustomMultiplier.Value < 0m))
        {
            throw new ArgumentOutOfRangeException(nameof(input.CustomMultiplier), "CustomMultiplier must be provided and non-negative for Custom mode.");
        }

        var roundedTenure = RoundTenure(input.TenureYears, input.RoundingRule);
        var twelveYearCapApplied = input.ApplyTwelveYearCap && roundedTenure > TwelveYearCapLimit;
        var effectiveTenureN = twelveYearCapApplied ? TwelveYearCapLimit : roundedTenure;

        var wageCapApplied = input.ApplyWageCap && input.ThreeTimesAvgWageCap > 0m && input.MonthlyWage > input.ThreeTimesAvgWageCap;
        var effectiveBaseWage = wageCapApplied ? input.ThreeTimesAvgWageCap : input.MonthlyWage;

        var multiplier = input.Mode switch
        {
            SeveranceMode.N => 1m,
            SeveranceMode.NPlusOne => 1m,
            SeveranceMode.TwoN => 2m,
            SeveranceMode.Custom => input.CustomMultiplier!.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(input.Mode), $"Unsupported SeveranceMode: {input.Mode}")
        };

        var statutorySeverance = RoundCurrency(effectiveBaseWage * effectiveTenureN * multiplier);

        var noticePayCapApplied = false;
        var noticePayBaseWage = 0m;
        var noticePay = 0m;
        if (input.Mode == SeveranceMode.NPlusOne)
        {
            noticePayCapApplied = input.ApplyNoticePayCap && input.ThreeTimesAvgWageCap > 0m && input.MonthlyWage > input.ThreeTimesAvgWageCap;
            noticePayBaseWage = noticePayCapApplied ? input.ThreeTimesAvgWageCap : input.MonthlyWage;
            noticePay = RoundCurrency(noticePayBaseWage);
        }

        var customAdjustment = RoundCurrency(input.CustomAdjustment);
        var grandTotal = RoundCurrency(statutorySeverance + noticePay + customAdjustment);
        var note = string.IsNullOrWhiteSpace(input.AdjustmentNote) ? null : input.AdjustmentNote.Trim();

        var breakdown = new List<SeveranceBreakdownItem>
        {
            new(
                "statutorySeverance",
                $"{FormatMoney(effectiveBaseWage)} × {FormatNumber(effectiveTenureN)} × {FormatNumber(multiplier)}",
                statutorySeverance)
        };

        if (input.Mode == SeveranceMode.NPlusOne)
        {
            breakdown.Add(new(
                "noticePay",
                $"{FormatMoney(noticePayBaseWage)} × 1",
                noticePay));
        }

        if (customAdjustment != 0m || note is not null)
        {
            breakdown.Add(new(
                "customAdjustment",
                note ?? (customAdjustment >= 0m ? $"+{FormatMoney(customAdjustment)}" : FormatMoney(customAdjustment)),
                customAdjustment));
        }

        return new SeveranceCalculationResult(
            RawMonthlyWage: RoundCurrency(input.MonthlyWage),
            EffectiveBaseWage: RoundCurrency(effectiveBaseWage),
            WageCapApplied: wageCapApplied,
            ThreeTimesAvgWageCap: RoundCurrency(input.ThreeTimesAvgWageCap),
            RawTenureYears: input.TenureYears,
            RoundedTenure: roundedTenure,
            EffectiveTenureN: effectiveTenureN,
            TwelveYearCapApplied: twelveYearCapApplied,
            Mode: input.Mode,
            Multiplier: multiplier,
            StatutorySeverance: statutorySeverance,
            NoticePayBaseWage: RoundCurrency(noticePayBaseWage),
            NoticePayCapApplied: noticePayCapApplied,
            NoticePay: noticePay,
            CustomAdjustment: customAdjustment,
            AdjustmentNote: note,
            GrandTotal: grandTotal,
            BreakdownItems: breakdown);
    }

    public static decimal RoundTenure(decimal tenureYears, TenureRoundingRule rule)
    {
        return rule switch
        {
            TenureRoundingRule.StatutoryHalfYear => RoundStatutoryHalfYear(tenureYears),
            TenureRoundingRule.Exact => Math.Round(tenureYears, 2, MidpointRounding.AwayFromZero),
            TenureRoundingRule.Ceiling => Math.Ceiling(tenureYears),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unsupported TenureRoundingRule: {rule}")
        };
    }

    private static decimal RoundStatutoryHalfYear(decimal tenureYears)
    {
        var floor = Math.Floor(tenureYears);
        var fraction = tenureYears - floor;
        if (fraction == 0m)
        {
            return floor;
        }

        return fraction < 0.5m ? floor + 0.5m : floor + 1.0m;
    }

    private static decimal RoundCurrency(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string FormatMoney(decimal value) =>
        value.ToString("N2", CultureInfo.InvariantCulture);

    private static string FormatNumber(decimal value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);
}
