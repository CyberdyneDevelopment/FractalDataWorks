using System;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Etl.Evaluations.ComponentIo;

/// <summary>The ComponentIo evaluation type (FDW-9496): what a pipeline component took in, passed on, rejected, how long it took and the code it failed with, judged when it finishes.</summary>
[Implementation(typeof(EvaluationTypes), "ComponentIo")]
public sealed class ComponentIoEvaluationType
    : EvaluationTypeOptionBase<ComponentRun, ComponentIoEvaluator, ComponentIoEvaluatorFactory, ComponentIoEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ComponentIoEvaluationType"/> class.</summary>
    public ComponentIoEvaluationType()
        : base(
            "ComponentIo",
            "Component rows",
            "What a pipeline component took in, passed on, rejected, how long it took and the code it failed with, judged when it finishes.",
            judges: ["ComponentRun"],
            fields: ComponentIoEvaluator.Fields,
            configurationFields: [])
    {
    }

    /// <inheritdoc/>
    /// <remarks>Attached at Component only.</remarks>
    public override bool CanAttachAt(IEvaluationSubjectKind kind) => string.Equals(kind.Name, "Component", StringComparison.Ordinal);
}
