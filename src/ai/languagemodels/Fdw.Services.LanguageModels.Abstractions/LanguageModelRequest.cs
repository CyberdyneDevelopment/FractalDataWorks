using System;
using System.Collections.Generic;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>What a consumer asks a model: the conversation so far, the tools offered, the reasoning effort and the most it may write.</summary>
public sealed class LanguageModelRequest
{
    /// <summary>Initializes a new instance of the <see cref="LanguageModelRequest"/> class.</summary>
    /// <param name="messages">The conversation so far.</param>
    /// <param name="tools">The tools offered to the model, each provider tool with its settings; empty when none are.</param>
    /// <param name="reasoningEffort">How much reasoning the model does. Stated by the caller on every call; there is no default.</param>
    /// <param name="maxOutputTokens">The most tokens the model may write. Stated by the caller on every call; there is no default.</param>
    /// <param name="systemInstruction">What the model is told before the conversation, or <see langword="null"/> for nothing.</param>
    /// <param name="parallelToolCalls">
    /// Whether the model may ask for several tool calls in one reply. <see langword="false"/> turns that off: the model asks for one call at most, and the
    /// provider's adapter writes the provider's own switch for it into the call.
    /// </param>
    public LanguageModelRequest(
        IReadOnlyList<LanguageModelMessage> messages,
        IReadOnlyList<LanguageModelToolDefinition> tools,
        IReasoningEffort reasoningEffort,
        int maxOutputTokens,
        string? systemInstruction,
        bool parallelToolCalls)
    {
        Messages = messages;
        Tools = tools;
        ReasoningEffort = reasoningEffort;
        MaxOutputTokens = maxOutputTokens;
        SystemInstruction = systemInstruction;
        ParallelToolCalls = parallelToolCalls;
    }

    /// <summary>Gets the conversation so far.</summary>
    public IReadOnlyList<LanguageModelMessage> Messages { get; }

    /// <summary>Gets the tools offered to the model.</summary>
    public IReadOnlyList<LanguageModelToolDefinition> Tools { get; }

    /// <summary>Gets how much reasoning the model does.</summary>
    public IReasoningEffort ReasoningEffort { get; }

    /// <summary>Gets the most tokens the model may write.</summary>
    public int MaxOutputTokens { get; }

    /// <summary>Gets what the model is told before the conversation, or <see langword="null"/> for nothing.</summary>
    public string? SystemInstruction { get; }

    /// <summary>
    /// Gets a value indicating whether the model may ask for several tool calls in one reply. When it is <see langword="false"/> the model asks for one call
    /// at most; every provider's adapter reads it where it writes the tools into the call, as the provider's own switch for calls at once.
    /// </summary>
    public bool ParallelToolCalls { get; }
}
