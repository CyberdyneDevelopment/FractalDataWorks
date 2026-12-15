namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The abstract pipeline one scenario makes (FDW-8724), the last answer it got, and the flow it added.</summary>
internal sealed class AbstractPipelineState
{
    /// <summary>Gets or sets the pipeline's name, once the scenario has asked for it to be made.</summary>
    internal string? Name { get; set; }

    /// <summary>Gets or sets the pipeline's id as it was made.</summary>
    internal string? Id { get; set; }

    /// <summary>Gets or sets the Id of the flow the scenario added.</summary>
    internal string? AddedFlow { get; set; }

    /// <summary>Gets or sets the last answer.</summary>
    internal Answer? Last { get; set; }

    /// <summary>Gets the last answer, which a step that checks it needs.</summary>
    internal Answer Answered => Last ?? throw new System.InvalidOperationException("The scenario checks an answer before it asks for one.");

    /// <summary>Gets the pipeline's name, which a step after its creation needs.</summary>
    internal string Made => Name ?? throw new System.InvalidOperationException("The scenario uses the pipeline before it made one.");
}
