using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads.Builders;

/// <summary>Inserts the output rows, restricted to the write columns when the load names them, plus the columns its value sources supply.</summary>
[TypeOption(typeof(LoadStepCommandBuilders), "Insert")]
public sealed class InsertLoadStepCommandBuilder : LoadStepCommandBuilderBase
{
    private const string LoadKind = "Insert";

    /// <summary>Initializes a new instance of the <see cref="InsertLoadStepCommandBuilder"/> class.</summary>
    public InsertLoadStepCommandBuilder() : base(LoadKind)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IReadOnlyList<IDataCommand>> Build(LoadCommandInput input)
    {
        if (input.Rows.Count == 0)
            return Built();

        var bindings = ValueBindings.Build(input.Row.ValueSources, input.Owner, input.Logger);
        if (!bindings.HasSucceeded(out var bindingsValue))
            return bindings.PassUp<IReadOnlyList<IDataCommand>>();
        var values = ValueBindings.RowValues(bindingsValue!, input.Owner, LoadKind, replacesRows: false, input.Now, input.Logger);
        if (!values.HasSucceeded(out var valuesValue))
            return values.PassUp<IReadOnlyList<IDataCommand>>();

        var writes = LoadColumns.Writes(input.Row);
        var shaped = LoadRows.Shape(input.Owner, input.Rows, writes.Count == 0 ? null : writes, valuesValue!, input.Logger);
        return !shaped.HasSucceeded(out var shapedValue)
            ? shaped.PassUp<IReadOnlyList<IDataCommand>>()
            : Built(new InsertCommand<IDictionary<string, object?>>(shapedValue!));
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> RequiredCapabilities(PipelineLoadStepConfiguration row) => [];
}
