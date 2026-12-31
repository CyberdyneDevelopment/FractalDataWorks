using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>Fills the <c>${name}</c> placeholders a configuration row states, from this copy's slot file or environment (FDW-8433).</summary>
[ReturnsResultCodeRange(60000, 69999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface ISlotValues
{
    /// <summary>Fills every placeholder in a text; a text that states none comes back as it is.</summary>
    /// <param name="text">The text the row states.</param>
    /// <param name="owner">What states it (the row and the field), which a refusal says.</param>
    /// <returns>The filled text, or why a placeholder cannot be filled: stated by neither the slot file nor the environment, or by both.</returns>
    Result<string> Fill(string text, string owner);
}
