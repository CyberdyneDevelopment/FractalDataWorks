using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Runs a Compute stage whose Built transformation reads and writes tables (FDW-1231): fills each table from the place the stage
/// names, hands the single values over, runs the compiled set, and sends each output where the stage routes it. The
/// transformation itself never learns where rows came from or went.
/// </summary>
internal static class ComputeSetRunner
{
    private const string StageSource = "Stage";
    private const string DataSetSource = "DataSet";
    private const string ReplaceRoute = "Replace";

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IEnumerable<IDictionary<string, object?>>>> Run(
        PipelineTransformConfiguration config,
        ICompiledCalculationSet set,
        IEnumerable<IDictionary<string, object?>> inputs,
        ITransformContext context,
        CancellationToken cancellationToken)
    {
        var incoming = inputs.ToList();
        var scalars = Scalars(config, context);
        if (!scalars.HasSucceeded(out var scalarsValue))
        {
            return scalars.PassUp<IEnumerable<IDictionary<string, object?>>>();
        }

        var tables = await Tables(config, incoming, context, cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue))
        {
            return tables.PassUp<IEnumerable<IDictionary<string, object?>>>();
        }

        // Why the token is checked around the call and not inside it (FDW-7428): ICompiledCalculationSet.Evaluate is synchronous and its contract takes no token,
        // so the rows are checked as they are copied in and out, and once before and once after the call.
        cancellationToken.ThrowIfCancellationRequested();
        var written = set.Evaluate(scalarsValue!, tablesValue!, RowHandler(config, context));
        cancellationToken.ThrowIfCancellationRequested();
        if (!written.HasSucceeded(out var writtenValue))
        {
            return written.PassUp<IEnumerable<IDictionary<string, object?>>>();
        }

        var routed = Route(config, incoming, writtenValue!.Tables, context, cancellationToken);
        var rowsOut = writtenValue.Tables.Values.Sum(rows => rows.Count);
        ComputeSetLog<ComputeTransformType>.SetApplied(context.Logger.ForOwner<ComputeTransformType>(), config.Name, incoming.Count, writtenValue.Tables.Count, rowsOut);
        return routed;
    }

    // The stage's rule for a row the set cannot build. Fail stops the stage; Skip reports the row as an error of the run and
    // drops it; Reject rejects it with its code. The run start already refused any other value.
    private static SetRowFailureHandler RowHandler(PipelineTransformConfiguration config, ITransformContext context) =>
        failure =>
        {
            if (string.Equals(config.ComputeOnRowFailure, RowFailureActions.Fail, StringComparison.Ordinal))
            {
                return false;
            }

            var record = new Dictionary<string, object?>(failure.Row, StringComparer.OrdinalIgnoreCase);
            ComputeSetLog<ComputeTransformType>.RowDropped(context.Logger.ForOwner<ComputeTransformType>(), config.Name, failure.Output, config.ComputeOnRowFailure!, failure.Reason);
            if (string.Equals(config.ComputeOnRowFailure, RowFailureActions.Reject, StringComparison.Ordinal))
            {
                context.Reject(config.Name, failure.Reason, record);
            }
            else
            {
                context.ReportError(failure.Reason, record);
            }

            return true;
        };

    [ReturnsResultCodes(20632)]
    private static Result<IReadOnlyDictionary<string, object?>> Scalars(PipelineTransformConfiguration config, ITransformContext context)
    {
        var values = new Dictionary<string, object?>(config.ComputeScalars.Count, StringComparer.Ordinal);
        foreach (var scalar in config.ComputeScalars)
        {
            if (!ComputeScalarValue.TryParse(scalar.ValueText, scalar.ValueType, out var value))
            {
                return Failure.From(ComputeSetLog<ComputeTransformType>.ScalarInvalid(context.Logger.ForOwner<ComputeTransformType>(), config.Name, scalar.InputName, scalar.ValueText, scalar.ValueType));
            }

            values[scalar.InputName] = value;
        }

        return Result<IReadOnlyDictionary<string, object?>>.Succeeded(values);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>>> Tables(
        PipelineTransformConfiguration config,
        List<IDictionary<string, object?>> incoming,
        ITransformContext context,
        CancellationToken cancellationToken)
    {
        var tables = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(StringComparer.Ordinal);
        foreach (var bound in config.ComputeTables)
        {
            var rows = await RowsOf(config, bound, incoming, context, cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue))
            {
                return rows.PassUp<IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>>();
            }

            tables[bound.TableName] = rowsValue!;
        }

        return Result<IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>>.Succeeded(tables);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>> RowsOf(
        PipelineTransformConfiguration config,
        PipelineTransformComputeTableConfiguration bound,
        List<IDictionary<string, object?>> incoming,
        ITransformContext context,
        CancellationToken cancellationToken)
    {
        if (string.Equals(bound.FromKind, StageSource, StringComparison.Ordinal))
        {
            var copied = new List<IReadOnlyDictionary<string, object?>>(incoming.Count);
            foreach (var row in incoming)
            {
                cancellationToken.ThrowIfCancellationRequested();
                copied.Add(new Dictionary<string, object?>(row, StringComparer.Ordinal));
            }

            return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(copied);
        }

        if (string.Equals(bound.FromKind, DataSetSource, StringComparison.Ordinal))
        {
            return await ComputeDataSetReader.ReadAll(context.DataGateway, config.Name, bound.TableName, bound.FromName!, context.Logger.ForOwner<ComputeTransformType>(), cancellationToken).ConfigureAwait(false);
        }

        return context.SharedState.TryGetValue(OutputKey(bound.FromName!), out var kept) && kept is List<IReadOnlyDictionary<string, object?>> rows
            ? Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(rows)
            : Failure.From(ComputeSetLog<ComputeTransformType>.NamedOutputMissing(context.Logger.ForOwner<ComputeTransformType>(), config.Name, bound.FromName!, bound.TableName));
    }

    // The output routed to Replace becomes the stage's rows; the others are kept under their names, added to what an earlier
    // output of that name already holds. With no Replace route the rows that arrived carry on unchanged.
    [ReturnsResultCodes]
    private static Result<IEnumerable<IDictionary<string, object?>>> Route(
        PipelineTransformConfiguration config,
        List<IDictionary<string, object?>> incoming,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> written,
        ITransformContext context,
        CancellationToken cancellationToken)
    {
        IEnumerable<IDictionary<string, object?>> stageRows = incoming;
        foreach (var route in config.ComputeOutputs)
        {
            var rows = written[route.OutputName];
            if (string.Equals(route.Route, ReplaceRoute, StringComparison.Ordinal))
            {
                var replaced = new List<IDictionary<string, object?>>(rows.Count);
                foreach (var row in rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    replaced.Add(new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase));
                }

                stageRows = replaced;
                continue;
            }

            var key = OutputKey(route.RouteName!);
            if (!context.SharedState.TryGetValue(key, out var kept) || kept is not List<IReadOnlyDictionary<string, object?>> keptRows)
            {
                keptRows = [];
                context.SharedState[key] = keptRows;
            }

            keptRows.AddRange(rows);
        }

        return Result<IEnumerable<IDictionary<string, object?>>>.Succeeded(stageRows);
    }

    private static string OutputKey(string name) => string.Concat("compute.output.", name);
}
