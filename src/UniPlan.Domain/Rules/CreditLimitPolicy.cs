using UniPlan.Domain.Entities;

namespace UniPlan.Domain.Rules;

/// <summary>GPA-based credit-hour limit (SRS 3.6).</summary>
public static class CreditLimitPolicy
{
    public const decimal MinScale = 0m;
    public const decimal MaxScale = 4m;

    public static int GetMaxCreditHours(decimal? gpa, IReadOnlyCollection<GpaCreditRule> rules, int noGpaMaxCreditHours)
    {
        if (gpa is null) return noGpaMaxCreditHours;
        var rule = rules.FirstOrDefault(r => r.Contains(gpa.Value));
        // Validated rule sets cover 0..4 without gaps; fall back to the most restrictive limit if data is broken.
        return rule?.MaxCreditHours ?? (rules.Count > 0 ? rules.Min(r => r.MaxCreditHours) : noGpaMaxCreditHours);
    }

    /// <summary>
    /// Checks that the bands cover 0.00–4.00 exactly once: no overlaps and no gaps (FR-ADM-17).
    /// Returns an empty list when the rule set is valid.
    /// </summary>
    public static IReadOnlyList<string> Validate(IReadOnlyCollection<GpaCreditRule> rules)
    {
        var errors = new List<string>();
        if (rules.Count == 0)
        {
            errors.Add("At least one GPA rule is required.");
            return errors;
        }

        foreach (var r in rules)
        {
            if (r.MinGpa < MinScale || r.MaxGpa > MaxScale)
                errors.Add($"GPA range {r.MinGpa:0.00}-{r.MaxGpa:0.00} is outside 0.00-4.00.");
            if (r.MinGpa > r.MaxGpa || (r.MinGpa == r.MaxGpa && !(r.MinInclusive && r.MaxInclusive)))
                errors.Add($"GPA range {r.MinGpa:0.00}-{r.MaxGpa:0.00} is empty or reversed.");
            if (r.MaxCreditHours < 1 || r.MaxCreditHours > 40)
                errors.Add("Maximum credit hours must be between 1 and 40.");
        }
        if (errors.Count > 0) return errors;

        var ordered = rules.OrderBy(r => r.MinGpa).ThenBy(r => r.MinInclusive ? 0 : 1).ToList();
        var first = ordered[0];
        var last = ordered[^1];
        if (first.MinGpa != MinScale || !first.MinInclusive)
            errors.Add("The first GPA range must start at 0.00 (inclusive).");
        if (last.MaxGpa != MaxScale || !last.MaxInclusive)
            errors.Add("The last GPA range must end at 4.00 (inclusive).");

        for (var i = 1; i < ordered.Count; i++)
        {
            var a = ordered[i - 1];
            var b = ordered[i];
            if (a.MaxGpa != b.MinGpa)
            {
                errors.Add(a.MaxGpa < b.MinGpa
                    ? $"GPA ranges leave a gap between {a.MaxGpa:0.00} and {b.MinGpa:0.00}."
                    : $"GPA ranges overlap between {b.MinGpa:0.00} and {a.MaxGpa:0.00}.");
            }
            else if (a.MaxInclusive == b.MinInclusive)
            {
                errors.Add(a.MaxInclusive
                    ? $"GPA {a.MaxGpa:0.00} belongs to two ranges."
                    : $"GPA {a.MaxGpa:0.00} belongs to no range.");
            }
        }
        return errors;
    }
}
