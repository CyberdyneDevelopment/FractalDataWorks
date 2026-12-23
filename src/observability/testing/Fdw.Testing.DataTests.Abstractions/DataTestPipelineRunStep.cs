namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>When the pipeline "&lt;pipeline&gt;" has run: the scenario runs the pipeline, or reads its last run.</summary>
public sealed class DataTestPipelineRunStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestPipelineRunStep"/> class.</summary>
    /// <param name="pipeline">The pipeline's name.</param>
    public DataTestPipelineRunStep(string pipeline)
    {
        Pipeline = pipeline;
    }

    /// <summary>Gets the pipeline's name.</summary>
    public string Pipeline { get; }
}
