using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Logging;
using Fdw.Services.Etl.Pipelines.Loads;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>Builds a lookup: columns of a reference input added to each row with a matching key.</summary>
[TypeOption(typeof(FlowComponentBuilders), "Lookup")]
public sealed class LookupFlowComponentBuilder : FlowComponentBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="LookupFlowComponentBuilder"/> class.</summary>
    public LookupFlowComponentBuilder() : base("Lookup")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20001, 20956, 91010)]
    [ReturnsResultCodeRange(20958, 20959)]
    public override Result<IFlowComponent> Create(PipelineComponentConfiguration component, FlowBuildContext context)
    {
        if (component.BatchSize is not { } batchSize)
        {
            return MissingSettings.Of(component, context);
        }

        var bring = Maps(component, "bring", null, context);
        if (!bring.HasSucceeded(out var bringValue) || bringValue is null)
        {
            return bring.PassUp<IFlowComponent>();
        }

        var joinIgnoresCase = context.JoinIgnoresCase;
        if (!joinIgnoresCase.HasSucceeded(out var joinIgnoresCaseValue))
        {
            return joinIgnoresCase.PassUp<IFlowComponent>();
        }

        return Result<IFlowComponent>.Succeeded(new FlowLookup(
            component.Name, Columns(component, "keys"), Columns(component, "referenceKeys"), bringValue, Unmatched(component), batchSize, joinIgnoresCaseValue, context.Logger));
    }
}
