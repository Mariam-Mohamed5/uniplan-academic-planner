using System.Text.RegularExpressions;
using UniPlan.Application.Common;

namespace UniPlan.Application.Validation;

/// <summary>Validates an incoming request model.</summary>
public interface IValidator<in T>
{
    IReadOnlyDictionary<string, string[]> Validate(T instance);
}

/// <summary>Small rule collector shared by all validators.</summary>
public abstract partial class ValidatorBase<T> : IValidator<T>
{
    public IReadOnlyDictionary<string, string[]> Validate(T instance)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (instance is null)
        {
            errors["body"] = new List<string> { "A request body is required." };
        }
        else
        {
            Rules(instance, (field, message) =>
            {
                if (!errors.TryGetValue(field, out var list)) errors[field] = list = new List<string>();
                if (!list.Contains(message)) list.Add(message);
            });
        }
        return errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
    }

    protected abstract void Rules(T x, Action<string, string> fail);

    protected static bool IsEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 254 && EmailRegex().IsMatch(value.Trim());

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();
}

public static class ValidationGuard
{
    /// <summary>Throws <see cref="RequestValidationException"/> if the request is invalid.</summary>
    public static void Ensure<T>(IValidator<T> validator, T request)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0) throw new RequestValidationException(errors);
    }
}
