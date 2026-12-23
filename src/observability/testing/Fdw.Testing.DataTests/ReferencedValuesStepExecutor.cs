using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>
/// Every value the container's fields hold is held by the referenced container's. The referenced values are read first and kept in memory, then the
/// container's rows are read as a stream. The two containers can be in different data stores.
/// </summary>
[TypeOption(typeof(DataTestStepExecutors), "ReferencedValues")]
public sealed class ReferencedValuesStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="ReferencedValuesStepExecutor"/> class.</summary>
    public ReferencedValuesStepExecutor()
        : base("ReferencedValues", typeof(DataTestReferencedValuesStep)) { }

    /// <inheritdoc />
    public override async Task<IGenericResult> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestReferencedValuesStep)step;
        if (typed.Fields.Count != typed.ReferencedFields.Count)
            return GenericResult.Failure(DataTestRunLog.FieldCountsDiffer(
                context.Logger, string.Join(", ", typed.Fields), string.Join(", ", typed.ReferencedFields)));

        var held = new HashSet<object?[]>(DataTestKeyComparer.Instance);
        var referenced = await DataTestContainerRows.Read(
            context, typed.ReferencedAddress, typed.ReferencedFields, filter: null,
            values =>
            {
                held.Add(values);
                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (referenced.IsFailure) return referenced;

        return await DataTestContainerRows.Read(
            context, typed.Address, typed.Fields, filter: null,
            values => Array.Exists(values, value => value is null) || held.Contains(values)
                ? GenericResult.Success()
                : GenericResult.Failure(DataTestRunLog.ValueNotHeld(
                    context.Logger, typed.Address.ToString(), string.Join(", ", typed.Fields), DataTestKeyComparer.Text(values),
                    typed.ReferencedAddress.ToString())),
            cancellationToken).ConfigureAwait(false);
    }
}
