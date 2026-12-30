namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The last answer of a host whose store cannot be reached (FDW-8826).</summary>
internal sealed class UnreachableStoreState
{
    /// <summary>Gets or sets the last answer.</summary>
    internal Answer? Last { get; set; }

    /// <summary>Gets or sets whether the host refused the connection: nothing listens at its address.</summary>
    internal bool Refused { get; set; }

    /// <summary>Gets the last answer, which a step that checks it needs.</summary>
    internal Answer Answered => Last ?? throw new System.InvalidOperationException("The scenario checks an answer before it asks for one.");
}
