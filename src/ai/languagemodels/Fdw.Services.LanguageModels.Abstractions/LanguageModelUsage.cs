namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>The tokens one call used, so a consumer can budget a turn.</summary>
/// <remarks>
/// The tokens read from the provider's cache and the reasoning tokens are parts of the input and the output, not more tokens. They are stated only by a
/// provider that reports them; null means the provider did not say, not none.
/// </remarks>
public sealed class LanguageModelUsage
{
    /// <summary>Initializes a new instance of the <see cref="LanguageModelUsage"/> class.</summary>
    /// <param name="inputTokens">The tokens the model read.</param>
    /// <param name="outputTokens">The tokens the model wrote.</param>
    public LanguageModelUsage(int inputTokens, int outputTokens)
    {
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
    }

    /// <summary>Gets the tokens the model read.</summary>
    public int InputTokens { get; }

    /// <summary>Gets the tokens the model wrote.</summary>
    public int OutputTokens { get; }

    /// <summary>Gets the tokens of <see cref="InputTokens"/> that the provider read from its cache; null when the provider does not report them.</summary>
    public int? CachedInputTokens { get; init; }

    /// <summary>Gets the tokens of <see cref="OutputTokens"/> that the model spent on its reasoning; null when the provider does not report them.</summary>
    public int? ReasoningTokens { get; init; }
}
