using FluentValidation;

namespace Fdw.Services.Settings.Validation;

/// <summary>
/// The rule a setting's name is held to. A name is segments joined by dots, as <c>Documents.PreviewMaxRows</c> and
/// <c>Model.X.ContextTokens</c> are; it starts with a letter, and each segment is letters, numbers, underscores or hyphens.
/// </summary>
/// <remarks>
/// A rule of the settings' own and not a looser name rule for every configuration: only a setting's name is read in segments.
/// </remarks>
public static class SettingNameRules
{
    /// <summary>The pattern a setting's name matches.</summary>
    public const string Pattern = @"^[a-zA-Z][a-zA-Z0-9_-]*(\.[a-zA-Z0-9_-]+)*$";

    /// <summary>Validates a setting's name: not empty, at most <paramref name="maxLength"/> characters, and dot-separated segments.</summary>
    /// <typeparam name="T">The type being validated.</typeparam>
    /// <param name="rule">The rule builder.</param>
    /// <param name="maxLength">The most characters the name may have.</param>
    /// <returns>The rule builder for further chaining.</returns>
    public static IRuleBuilderOptions<T, string> IsValidSettingName<T>(this IRuleBuilder<T, string> rule, int maxLength)
    {
        return rule
            .NotEmpty()
            .MaximumLength(maxLength)
            .Matches(Pattern)
            .WithMessage("Must start with a letter and contain only letters, numbers, underscores or hyphens, in segments joined by single dots");
    }
}
