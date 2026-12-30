using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>
/// Service for reading, persisting, and validating DataSet schema definitions.
/// </summary>
/// <remarks>
/// All ConfigurationDb access is delegated to <see cref="DataSetConfigurationProvider"/>,
/// which owns the gateway for the DataSet domain. This service contains only orchestration
/// logic (load → validate) with no direct gateway calls.
/// </remarks>
public sealed class DataSetSchemaService : IDataSetSchemaService
{
    private readonly DataSetConfigurationProvider _provider;
    private readonly ILogger<DataSetSchemaService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetSchemaService"/> class.
    /// </summary>
    /// <param name="provider">Domain configuration provider owning all DataSet gateway access.</param>
    /// <param name="logger">Optional logger instance.</param>
    public DataSetSchemaService(
        DataSetConfigurationProvider provider,
        ILogger<DataSetSchemaService>? logger = null)
    {
        _provider = provider;
        _logger = logger ?? NullLogger<DataSetSchemaService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<DataSetFieldDefinition>>> GetSchema(
        Guid dataSetId, CancellationToken cancellationToken = default)
    {
        DataSetSchemaLog<DataSetSchemaService>.GetSchemaStarted(_logger, dataSetId);

        // A dataset's fields are its own child rows, so they arrive with the dataset -- there is no
        // separate field read to make.
        var loaded = await _provider.Get(dataSetId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsCancelled)
        {
            return loaded.PassUp<IReadOnlyList<DataSetFieldDefinition>>();
        }

        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is null)
        {
            return loaded.Caused(DataSetSchemaLog<DataSetSchemaService>.GetSchemaFailed(_logger, dataSetId,
                    loaded.NoValueReason().Message)).PassUp<IReadOnlyList<DataSetFieldDefinition>>();
        }

        IReadOnlyList<DataSetFieldDefinition> fields =
            [.. loadedValue.Fields.Select(f => new DataSetFieldDefinition
            {
                DataSetId = dataSetId,
                FieldName = f.Name,
                ScalarTypeName = f.TypeName,
                IsNullable = f.IsNullable,
                Ordinal = f.Ordinal,
                Description = f.Description,
            })];

        DataSetSchemaLog<DataSetSchemaService>.GetSchemaSucceeded(_logger, dataSetId, fields.Count);
        return Result<IReadOnlyList<DataSetFieldDefinition>>.Succeeded(fields);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> SaveSchema(
        Guid dataSetId,
        IReadOnlyList<DataSetFieldDefinition> fields,
        CancellationToken cancellationToken = default)
    {
        DataSetSchemaLog<DataSetSchemaService>.SaveSchemaStarted(_logger, dataSetId, fields.Count);

        // A field's data type is a DataTypes option name (FDW-1159); a field that states none is not typed yet.
        var typed = DataTypeValidator.Validate(
            fields.Select(f => f.ScalarTypeName).Where(name => !string.IsNullOrEmpty(name)), _logger);
        if (!typed.IsSuccess) return typed;

        // The fields hang from the dataset, so the write is a save of the dataset carrying them.
        var loaded = await _provider.Get(dataSetId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsCancelled)
        {
            return loaded.WithoutValue();
        }

        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is null)
        {
            return loaded.Caused(DataSetSchemaLog<DataSetSchemaService>.SaveSchemaFailed(_logger, dataSetId,
                    loaded.NoValueReason().Message)).PassUp();
        }

        var dataSet = loadedValue;
        dataSet.Fields = [.. fields.Select(f => new DataSetFieldConfiguration
        {
            Name = f.FieldName,
            TypeName = f.ScalarTypeName,
            IsNullable = f.IsNullable,
            Ordinal = f.Ordinal,
            Description = f.Description,
        })];

        var result = await _provider
            .Update(dataSet, dataSet.Domain, dataSet.Implementation, dataSet.Name, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            // Only a failure is the save's failure; a cancelled save passes up as it is (FDW-6065).
            if (result.IsFailure)
            {
                return result.Caused(DataSetSchemaLog<DataSetSchemaService>.SaveSchemaFailed(_logger, dataSetId,
                        result.FailureReason().Message));
            }

            return result;
        }

        DataSetSchemaLog<DataSetSchemaService>.SaveSchemaSucceeded(_logger, dataSetId);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> ValidateConformance(
        Guid physicalDataSetId, Guid abstractDataSetId,
        CancellationToken cancellationToken = default)
    {
        DataSetSchemaLog<DataSetSchemaService>.ConformanceCheckStarted(_logger, physicalDataSetId, abstractDataSetId);

        var physicalResult = await GetSchema(physicalDataSetId, cancellationToken).ConfigureAwait(false);

        if (!physicalResult.HasSucceeded(out var physical))
        {
            // Only a failure is the read's failure; a cancelled read passes up as it is (FDW-6065).
            if (physicalResult.IsFailure)
            {
                return physicalResult.Caused(DataSetSchemaLog<DataSetSchemaService>.GetSchemaFailed(_logger, physicalDataSetId,
                        physicalResult.FailureReason().Message)).PassUp();
            }

            return physicalResult.PassUp();
        }

        var abstractResult = await GetSchema(abstractDataSetId, cancellationToken).ConfigureAwait(false);

        if (!abstractResult.HasSucceeded(out var abstractResultValue))
        {
            // Only a failure is the read's failure; a cancelled read passes up as it is (FDW-6065).
            if (abstractResult.IsFailure)
            {
                return abstractResult.Caused(DataSetSchemaLog<DataSetSchemaService>.GetSchemaFailed(_logger, abstractDataSetId,
                        abstractResult.FailureReason().Message)).PassUp();
            }

            return abstractResult.PassUp();
        }

        var physicalFields = physical!;

        foreach (var abstractField in abstractResultValue!)
        {
            var match = physicalFields.FirstOrDefault(f =>
                string.Equals(f.FieldName, abstractField.FieldName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.ScalarTypeName, abstractField.ScalarTypeName, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                return Failure.From(DataSetSchemaLog<DataSetSchemaService>.ConformanceCheckFailed(_logger, physicalDataSetId, abstractField.FieldName));
            }
        }

        DataSetSchemaLog<DataSetSchemaService>.ConformanceCheckPassed(_logger, physicalDataSetId, abstractDataSetId);
        return Result.Succeeded();
    }
}
