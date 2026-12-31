using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Calculations;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations;

/// <summary>
/// Default implementation of <see cref="ICalculationInputResolver"/>.
/// Resolves DataSet inputs to the data set's rows, read as the caller; an input of any other kind is refused.
/// </summary>
public sealed class DefaultCalculationInputResolver : ICalculationInputResolver
{
    private readonly ILogger<DefaultCalculationInputResolver> _logger;
    private readonly IDataSetRowReader? _rowReader;

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultCalculationInputResolver"/>.
    /// </summary>
    /// <param name="logger">The logger instance. Falls back to NullLogger if null.</param>
    /// <param name="rowReader">
    /// Reads a DataSet input's rows. When none is registered a DataSet input refuses with a coded failure instead of reading nothing.
    /// </param>
    public DefaultCalculationInputResolver(ILogger<DefaultCalculationInputResolver>? logger, IDataSetRowReader? rowReader = null)
    {
        _logger = logger ?? NullLogger<DefaultCalculationInputResolver>.Instance;
        _rowReader = rowReader;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ResolvedCalculationInput>>> Resolve(
        IReadOnlyList<CalculationInput> inputs,
        ICalculationContext context,
        CancellationToken cancellationToken = default)
    {
        var resolved = new List<ResolvedCalculationInput>(inputs.Count);

        foreach (var input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CalculationEntityLog<DefaultCalculationInputResolver>.InputResolutionStarted(_logger, input.InputAlias, input.Kind.Name);

            try
            {
                if (input.Kind != CalculationInputKinds.ByName("DataSet"))
                {
                    // Why a refusal and not a skip: a stored input of a removed kind would leave the calculation running without it.
                    return Failure.From(CalculationEntityLog<DefaultCalculationInputResolver>.InputKindNotRead(_logger, input.InputAlias));
                }

                var read = await ReadDataSet(input, context, cancellationToken).ConfigureAwait(false);
                if (!read.HasSucceeded(out var readValue) || readValue is not { } rows)
                {
                    return read.PassUp<IReadOnlyList<ResolvedCalculationInput>>();
                }

                resolved.Add(new ResolvedCalculationInput
                {
                    InputAlias = input.InputAlias,
                    Kind = input.Kind,
                    ResolvedValue = rows
                });

                CalculationEntityLog<DefaultCalculationInputResolver>.InputResolutionSucceeded(_logger, input.InputAlias, rows.Count);
            }
            catch (Exception ex)
            {
                return Failure.From(CalculationEntityLog<DefaultCalculationInputResolver>.InputResolutionFailed(_logger, ex, input.InputAlias));
            }
        }

        return Result<IReadOnlyList<ResolvedCalculationInput>>.Succeeded(resolved);
    }

    // The rows of a DataSet input, read through the context's gateway so the data store applies the caller's access, up to the row
    // cap the host states. A run whose host states no cap has no caller to read as, and refuses.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> ReadDataSet(
        CalculationInput input, ICalculationContext context, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.DataSetName))
            return Failure.From(CalculationEntityLog<DefaultCalculationInputResolver>.DataSetInputNamesNoDataSet(_logger, input.InputAlias));

        if (_rowReader is null)
            return Failure.From(CalculationEntityLog<DefaultCalculationInputResolver>.DataSetRowReaderNotRegistered(_logger, input.InputAlias));

        if (!context.Parameters.TryGetValue(CalculationDataSetRead.RowCapParameterName, out var cap) || cap is not int rowCap || rowCap <= 0)
            return Failure.From(CalculationEntityLog<DefaultCalculationInputResolver>.DataSetInputHasNoCaller(_logger, input.InputAlias));

        return await _rowReader.Read(context.DataGateway, input.DataSetName, rowCap, cancellationToken).ConfigureAwait(false);
    }
}
