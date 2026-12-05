using UniPlan.Domain.Entities;
using UniPlan.Domain.Rules;
using Xunit;

namespace UniPlan.Application.Tests;

public class CreditLimitPolicyTests
{
    [Theory]
    [InlineData(null, 18)]
    [InlineData("0.00", 12)]
    [InlineData("1.49", 12)]
    [InlineData("1.50", 15)]
    [InlineData("2.00", 15)]
    [InlineData("2.01", 18)]
    [InlineData("3.00", 18)]
    [InlineData("3.01", 21)]
    [InlineData("4.00", 21)]
    public void Sample_rules_match_the_SRS_table(string? gpa, int expected)
    {
        decimal? g = gpa is null ? null : decimal.Parse(gpa, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, CreditLimitPolicy.GetMaxCreditHours(g, TestWorld.SampleRules(), 18));
    }

    [Fact]
    public void Sample_rules_are_valid() => Assert.Empty(CreditLimitPolicy.Validate(TestWorld.SampleRules()));

    [Fact]
    public void Detects_gap_between_ranges()
    {
        var rules = TestWorld.SampleRules();
        rules[1].MaxGpa = 1.9m;
        Assert.Contains(CreditLimitPolicy.Validate(rules), e => e.Contains("gap"));
    }

    [Fact]
    public void Detects_overlapping_ranges()
    {
        var rules = TestWorld.SampleRules();
        rules[1].MaxGpa = 2.5m;
        Assert.Contains(CreditLimitPolicy.Validate(rules), e => e.Contains("overlap"));
    }

    [Fact]
    public void Detects_boundary_counted_twice()
    {
        var rules = TestWorld.SampleRules();
        rules[2].MinInclusive = true; // 2.00 is already in the 1.50–2.00 band
        Assert.Contains(CreditLimitPolicy.Validate(rules), e => e.Contains("two ranges"));
    }

    [Fact]
    public void Detects_boundary_in_no_range()
    {
        var rules = TestWorld.SampleRules();
        rules[0].MaxInclusive = false;
        rules[1].MinInclusive = false;
        Assert.Contains(CreditLimitPolicy.Validate(rules), e => e.Contains("no range"));
    }

    [Fact]
    public void Requires_full_scale()
    {
        var rules = new List<GpaCreditRule> { new() { MinGpa = 0, MaxGpa = 3.5m, MaxCreditHours = 18 } };
        Assert.Contains(CreditLimitPolicy.Validate(rules), e => e.Contains("4.00"));
    }
}
