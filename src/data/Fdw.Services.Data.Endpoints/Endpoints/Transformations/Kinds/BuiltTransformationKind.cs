using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Abstractions.Trees;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Etl.Transforms;
using Fdw.Conventions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The Built kind: the fields a calculation reads and what it produces. It produces either <c>results</c>, each a formula whose
/// answer is a column of the record, or <c>tableOutputs</c>, each a table of rows made from the <c>tableInputs</c> and
/// <c>derived</c> values. It refuses the members of the Field kind, and a transformation does not state both kinds of output.
/// </summary>
/// <remarks>
/// A definition is checked by the calculation engine against the platform's limit settings before anything is stored, so a
/// definition that saves is one a pipeline run can compile. It is stored as rows, not as text.
/// </remarks>
[TypeOption(typeof(TransformationKinds), "Built", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class BuiltTransformationKind : TransformationKindBase
{
    /// <summary>Initializes a new instance of the <see cref="BuiltTransformationKind"/> class.</summary>
    public BuiltTransformationKind() : base("Built")
    {
    }

    /// <inheritdoc />
    public override async Task<IGenericResult<ITransformationImplementationConfiguration>> Prepare(
        CreateTransformationRequest request, TransformationKindContext context, CancellationToken cancellationToken = default)
    {
        var refusal = FieldMemberRefusal(request.TransformationType, request.Parameters, context);
        if (refusal is not null)
        {
            return Refused(refusal);
        }

        if (request.Inputs is null)
        {
            return Refused(TransformationKindLog.MemberRequired(context.Logger, Name, "inputs"));
        }

        if (request.TableOutputs is { Count: > 0 })
        {
            return await BuiltSet(request.Name, request.Description, request.Inputs, request.Results, request.TableInputs ?? [], request.Derived ?? [], request.TableOutputs, context, cancellationToken).ConfigureAwait(false);
        }

        if (request.Results is null)
        {
            return Refused(TransformationKindLog.MemberRequired(context.Logger, Name, "results"));
        }

        var tableMember = TableMemberRefusal(request.Name, request.TableInputs, request.Derived, context);
        return tableMember is not null ? Refused(tableMember) : await Built(request.Name, request.Description, request.Inputs, request.Results, context, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task<IGenericResult<ITransformationImplementationConfiguration>> PrepareUpdate(
        UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context, CancellationToken cancellationToken = default)
    {
        var refusal = FieldMemberRefusal(request.TransformationType, request.Parameters, context);
        if (refusal is not null)
        {
            return Refused(refusal);
        }

        if (existing is not BuiltTransformationConfiguration stored)
        {
            return Refused(BuiltTransformationEndpointLog.NotBuilt(context.Logger, existing.Name, existing.Implementation));
        }

        var prepared = request.TableOutputs is { Count: > 0 } || (request.Results is null && stored.TableOutputs.Count > 0)
            ? await UpdateSet(request, stored, context, cancellationToken).ConfigureAwait(false)
            : await UpdateRecord(request, stored, context, cancellationToken).ConfigureAwait(false);
        if (prepared.IsSuccess)
        {
            // The new definition takes the stored one's Id, so the same transformation is replaced and not added.
            prepared.Value!.Id = stored.Id;
        }

        return prepared;
    }

    /// <inheritdoc />
    public override void Describe(ITransformationImplementationConfiguration transformation, TransformationPayload payload)
    {
        if (transformation is not BuiltTransformationConfiguration built)
        {
            return;
        }

        payload.Inputs = [.. built.Inputs.OrderBy(i => i.ExecutionOrder).Select(i => new TransformationInputPayload { Name = i.Name, ValueType = i.ValueType })];
        payload.Outputs = [.. built.Outputs.OrderBy(o => o.ExecutionOrder).Select(o => new TransformationOutputPayload { Name = o.Name, IsKept = o.IsKept })];
    }

    /// <inheritdoc />
    /// <remarks>
    /// A record calculation's results are typed by the calculation engine from the stored formulas. A definition the engine refuses
    /// leaves its results untyped and is logged, so one bad definition does not fail a list of many. A set's outputs are tables and
    /// have no value type.
    /// </remarks>
    public override async Task AddValueTypes(
        ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)
    {
        if (transformation is not BuiltTransformationConfiguration { TableOutputs.Count: 0 } built)
        {
            return;
        }

        var kinds = await StoredResultKinds(built, context, cancellationToken).ConfigureAwait(false);
        if (kinds.IsFailure)
        {
            BuiltTransformationEndpointLog.ValueTypesUnknown(context.Logger, built.Name);
            return;
        }

        foreach (var output in payload.Outputs)
        {
            if (kinds.Value!.TryGetValue(output.Name, out var kind))
            {
                output.ValueType = kind.Name;
                output.DataType = kind.DataTypeName;
            }
        }
    }

    /// <inheritdoc />
    public override async Task<IGenericResult> Detail(
        ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)
    {
        Describe(transformation, payload);
        await AddValueTypes(transformation, payload, context, cancellationToken).ConfigureAwait(false);
        if (transformation is not BuiltTransformationConfiguration built)
        {
            return GenericResult.Failure(BuiltTransformationEndpointLog.NotBuilt(context.Logger, transformation.Name, transformation.Implementation));
        }

        if (built.TableOutputs.Count > 0)
        {
            return await DetailSet(built, payload, context, cancellationToken).ConfigureAwait(false);
        }

        var results = await StoredResults(built, context, cancellationToken).ConfigureAwait(false);
        if (results.IsFailure)
        {
            return results;
        }

        payload.Results = [.. results.Value!];
        return GenericResult.Success();
    }

    private static async Task<IGenericResult> DetailSet(
        BuiltTransformationConfiguration built, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken)
    {
        var set = await StoredSet(built, context, cancellationToken).ConfigureAwait(false);
        if (set.IsFailure)
        {
            return set;
        }

        payload.TableInputs = [.. set.Value!.TableInputs.Select(item => BuiltSetPayloads.Of(item))];
        payload.Derived = [.. set.Value.Derived.Select(item => BuiltSetPayloads.Of(item))];
        payload.TableOutputs = [.. set.Value.Outputs.Select(item => BuiltSetPayloads.Of(item))];
        return GenericResult.Success();
    }

    [ApprovedFallback("an update that omits a field keeps the stored value")]
    private static async Task<IGenericResult<ITransformationImplementationConfiguration>> UpdateRecord(
        UpdateTransformationRequest request, BuiltTransformationConfiguration stored, TransformationKindContext context, CancellationToken cancellationToken)
    {
        var tableMember = TableMemberRefusal(stored.Name, request.TableInputs, request.Derived, context);
        if (tableMember is not null)
        {
            return Refused(tableMember);
        }

        var results = request.Results is not null ? GenericResult<IList<BuiltResultPayload>>.Success(request.Results) : await StoredResults(stored, context, cancellationToken).ConfigureAwait(false);
        return results.IsFailure
            ? results.ToNewResult<ITransformationImplementationConfiguration>()
            : await Built(stored.Name, request.Description ?? stored.Description, request.Inputs ?? StoredInputs(stored), results.Value!, context, cancellationToken).ConfigureAwait(false);
    }

    [ApprovedFallback("an update that omits a field keeps the stored value")]
    private static async Task<IGenericResult<ITransformationImplementationConfiguration>> UpdateSet(
        UpdateTransformationRequest request, BuiltTransformationConfiguration stored, TransformationKindContext context, CancellationToken cancellationToken)
    {
        if (request.Results is { Count: > 0 })
        {
            return Refused(BuiltTransformationEndpointLog.ResultsAndTableOutputs(context.Logger, stored.Name));
        }

        var current = await StoredSet(stored, context, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure)
        {
            return current.ToNewResult<ITransformationImplementationConfiguration>();
        }

        var set = current.Value!;
        var tables = request.TableInputs ?? [.. set.TableInputs.Select(item => BuiltSetPayloads.Of(item))];
        var derived = request.Derived ?? [.. set.Derived.Select(item => BuiltSetPayloads.Of(item))];
        var outputs = request.TableOutputs ?? [.. set.Outputs.Select(item => BuiltSetPayloads.Of(item))];
        return await BuiltSet(stored.Name, request.Description ?? stored.Description, request.Inputs ?? StoredInputs(stored), null, tables, derived, outputs, context, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IGenericResult<ITransformationImplementationConfiguration>> BuiltSet(
        string name,
        string? description,
        IList<TransformationInputPayload> inputs,
        IList<BuiltResultPayload>? results,
        IList<TableInputPayload> tables,
        IList<DerivedValuePayload> derived,
        IList<TableOutputPayload> outputs,
        TransformationKindContext context,
        CancellationToken cancellationToken)
    {
        if (results is { Count: > 0 })
        {
            return Refused(BuiltTransformationEndpointLog.ResultsAndTableOutputs(context.Logger, name));
        }

        var prepared = await BuiltSetSupport.Prepare(context.Settings, name, description, inputs, tables, derived, outputs, context.Logger, cancellationToken).ConfigureAwait(false);
        return prepared.IsFailure
            ? prepared.ToNewResult<ITransformationImplementationConfiguration>()
            : GenericResult<ITransformationImplementationConfiguration>.Success(prepared.Value!);
    }

    private IGenericMessage? FieldMemberRefusal(string? transformationType, IList<TransformationParameterPayload>? parameters, TransformationKindContext context)
    {
        if (!string.IsNullOrWhiteSpace(transformationType))
        {
            return TransformationKindLog.MemberNotForKind(context.Logger, Name, "transformationType");
        }

        return parameters is { Count: > 0 }
            ? TransformationKindLog.MemberNotForKind(context.Logger, Name, "parameters")
            : null;
    }

    // Table inputs and derived values only mean something to a transformation that writes tables.
    private static IGenericMessage? TableMemberRefusal(string name, IList<TableInputPayload>? tables, IList<DerivedValuePayload>? derived, TransformationKindContext context)
    {
        if (tables is { Count: > 0 })
        {
            return BuiltTransformationEndpointLog.TableMemberWithoutTableOutputs(context.Logger, name, "tableInputs");
        }

        return derived is { Count: > 0 }
            ? BuiltTransformationEndpointLog.TableMemberWithoutTableOutputs(context.Logger, name, "derived")
            : null;
    }

    private static async Task<IGenericResult<ITransformationImplementationConfiguration>> Built(
        string name, string? description, IList<TransformationInputPayload> inputs, IList<BuiltResultPayload> results, TransformationKindContext context,
        CancellationToken cancellationToken)
    {
        var prepared = await BuiltTransformationSupport.Prepare(context.Settings, name, description, inputs, results, context.Logger, cancellationToken).ConfigureAwait(false);
        return prepared.IsFailure
            ? prepared.ToNewResult<ITransformationImplementationConfiguration>()
            : GenericResult<ITransformationImplementationConfiguration>.Success(prepared.Value!);
    }

    private static IList<TransformationInputPayload> StoredInputs(BuiltTransformationConfiguration stored) =>
        [.. stored.Inputs.OrderBy(i => i.ExecutionOrder).Select(i => new TransformationInputPayload { Name = i.Name, ValueType = i.ValueType })];

    // The stored set is read from its rows, which are refused when they do not form a set; they are never repaired.
    private static async Task<IGenericResult<Fdw.Services.Calculations.Abstractions.Sets.CalculationSetDefinition>> StoredSet(
        BuiltTransformationConfiguration stored, TransformationKindContext context, CancellationToken cancellationToken)
    {
        var limits = await CalculationLimitSettings.Read(context.Settings, context.Logger, cancellationToken).ConfigureAwait(false);
        return limits.IsFailure
            ? limits.ToNewResult<Fdw.Services.Calculations.Abstractions.Sets.CalculationSetDefinition>()
            : BuiltTransformationSetReader.ToDefinition(stored, limits.Value!, context.Logger);
    }

    // The stored formulas are read from their rows by the converter, which refuses rows that do not form one tree per result.
    private static async Task<IGenericResult<IList<BuiltResultPayload>>> StoredResults(
        BuiltTransformationConfiguration stored, TransformationKindContext context, CancellationToken cancellationToken)
    {
        var limits = await CalculationLimitSettings.Read(context.Settings, context.Logger, cancellationToken).ConfigureAwait(false);
        if (limits.IsFailure)
        {
            return limits.ToNewResult<IList<BuiltResultPayload>>();
        }

        var array = BuiltTransformationConverter.ToArray(stored, limits.Value!, context.Logger);
        return array.IsFailure
            ? array.ToNewResult<IList<BuiltResultPayload>>()
            : GenericResult<IList<BuiltResultPayload>>.Success(
                [.. array.Value!.Results.Select(result => new BuiltResultPayload { Name = result.Name, IsKept = result.Emit, Formula = BuiltFormulaReader.ToPayload(result.Expression) })]);
    }

    private static async Task<IGenericResult<IReadOnlyDictionary<string, ICalculationValueKind>>> StoredResultKinds(
        BuiltTransformationConfiguration stored, TransformationKindContext context, CancellationToken cancellationToken)
    {
        var limits = await CalculationLimitSettings.Read(context.Settings, context.Logger, cancellationToken).ConfigureAwait(false);
        if (limits.IsFailure)
        {
            return limits.ToNewResult<IReadOnlyDictionary<string, ICalculationValueKind>>();
        }

        var array = BuiltTransformationConverter.ToArray(stored, limits.Value!, context.Logger);
        return array.IsFailure
            ? array.ToNewResult<IReadOnlyDictionary<string, ICalculationValueKind>>()
            : CalculationArrayValidator.ResultKinds(array.Value!, limits.Value!, context.Logger);
    }

    private static IGenericResult<ITransformationImplementationConfiguration> Refused(IGenericMessage message) =>
        GenericResult<ITransformationImplementationConfiguration>.Failure(message);
}
