using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Pipelines.TestDouble;

/// <summary>A pipeline type whose pipelines are all abstract (FDW-8724): planned, never run, so a start of one is refused before any runner is asked.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PipelineTypes), OptionName)]
public sealed class PlannedOnlyPipelineType : RecordingPipelineTypeBase<long, long>
{
    /// <summary>The type's name.</summary>
    public const string OptionName = "PlannedOnly";

    /// <summary>Initializes a new instance of the <see cref="PlannedOnlyPipelineType"/> class.</summary>
    public PlannedOnlyPipelineType()
        : base(OptionName, "Queued")
    {
    }

    /// <inheritdoc />
    public override bool IsAbstract(IPipelineImplementationConfiguration pipeline) => true;
}
