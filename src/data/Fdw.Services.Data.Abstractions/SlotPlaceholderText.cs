using System;
using System.Text.RegularExpressions;

namespace Fdw.Services.Data.Abstractions;

/// <summary>What a slot placeholder looks like in a row's text: <c>${name}</c> (FDW-5847, FDW-8433).</summary>
public static class SlotPlaceholderText
{
    /// <summary>The pattern of one placeholder; its group <c>name</c> is the name to fill.</summary>
    public const string Pattern = @"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}";

    private static readonly Regex Placeholder = new(Pattern, RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(1000));

    /// <summary>Whether a text states at least one placeholder, so a rule about its filled form cannot be judged on the text as stored.</summary>
    /// <param name="text">The text a row states.</param>
    /// <returns><see langword="true"/> when it states a placeholder.</returns>
    public static bool IsStatedIn(string? text) => text is { Length: > 0 } && Placeholder.IsMatch(text);
}
