using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Calculations;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Abstractions.CalculationSources;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations;

/// <summary>
/// Default implementation of <see cref="ICalculationEntityService"/>.
/// All persistence is routed through <see cref="CalculationConfigurationProvider"/>'s keystone
/// Get/Save: a single Get composes the full aggregate (header + Inputs + Steps + the
/// kind's typed body) and a single Save cascade-persists it. There is no hand-assembly, no Row types, and
/// no per-type typed-body load/save.
/// </summary>
public sealed class CalculationEntityService : ICalculationEntityService
{
    /// <summary>
    /// The domain these calculations are configured members of — the value the domain row carries
    /// and the provider was constructed against.
    /// </summary>
    private const string CalculationEntityDomain = "CalculationEntity";

    private readonly ICalculationConfigurationProvider _provider;
    private readonly ICalculationInputResolver _inputResolver;
    private readonly ILogger<CalculationEntityService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="CalculationEntityService"/>.
    /// </summary>
    public CalculationEntityService(
        ICalculationConfigurationProvider provider,
        ICalculationInputResolver inputResolver,
        ILogger<CalculationEntityService>? logger)
    {
        _provider = provider;
        _inputResolver = inputResolver;
        _logger = logger ?? NullLogger<CalculationEntityService>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ICalculationEntity>> GetCalculation(
        string name,
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.GetCalculationStarted(_logger, name);

            var result = await _provider.Get(name, cancellationToken).ConfigureAwait(false);
            if (!result.HasSucceeded(out var resultValue))
                return result.PassUp<ICalculationEntity>();

            if (resultValue is null)
                return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationNotFound(_logger, name));

            CalculationEntityLog<CalculationEntityService>.GetCalculationSucceeded(_logger, name);
            return Result<ICalculationEntity>.Succeeded(MapToEntity(resultValue));
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationLoadFailed(_logger, ex, name));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ICalculationEntity>> GetCalculationById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var idString = id.ToString();
        try
        {
            CalculationEntityLog<CalculationEntityService>.GetCalculationStarted(_logger, idString);

            var result = await _provider.Get(id, cancellationToken).ConfigureAwait(false);
            if (!result.HasSucceeded(out var resultValue))
                return result.PassUp<ICalculationEntity>();

            if (resultValue is null)
                return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationNotFound(_logger, idString));

            var entity = MapToEntity(resultValue);
            CalculationEntityLog<CalculationEntityService>.GetCalculationSucceeded(_logger, entity.Name);
            return Result<ICalculationEntity>.Succeeded(entity);
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationLoadFailed(_logger, ex, idString));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ICalculationEntity>>> ListCalculations(
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.ListCalculationsStarted(_logger);

            var headersResult = await _provider.Get(cancellationToken).ConfigureAwait(false);
            if (!headersResult.HasSucceeded(out var headersResultValue) || headersResultValue is null)
                return headersResult.PassUp<IReadOnlyList<ICalculationEntity>>();

            var headers = headersResultValue;
            var entities = new List<ICalculationEntity>(headers.Count);
            foreach (var header in headers)
            {
                var full = await _provider.Get(header.Id, cancellationToken).ConfigureAwait(false);
                if (!full.HasSucceeded(out var fullValue))
                    return full.PassUp<IReadOnlyList<ICalculationEntity>>();
                if (fullValue is not null)
                    entities.Add(MapToEntity(fullValue));
            }

            CalculationEntityLog<CalculationEntityService>.ListCalculationsSucceeded(_logger, entities.Count);
            return Result<IReadOnlyList<ICalculationEntity>>.Succeeded(entities);
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.ListCalculationsFailed(_logger, ex));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(21001, 21002)]
    public Task<Result> ValidateCalculation(
        ICalculationEntity entity,
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.ValidateCalculationStarted(_logger, entity.Name);

            if (CalculationEntityTypes.ByName(entity.CalculationEntityType) == CalculationEntityTypes.NotFound)
            {
                return Task.FromResult<Result>(
                    Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationValidationFailed(
                            _logger,
                            entity.Name,
                            $"Unknown calculation entity type '{entity.CalculationEntityType}'")));
            }

            CalculationEntityLog<CalculationEntityService>.ValidateCalculationPassed(_logger, entity.Name);
            return Task.FromResult<Result>(Result.Succeeded());
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result>(
                Failure.From(CalculationEntityLog<CalculationEntityService>.ValidateCalculationFailed(_logger, ex, entity.Name)));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ICalculationEntity>> CreateCalculation(
        string name,
        string? description,
        string calculationEntityType,
        IReadOnlyList<CalculationInput> inputs,
        CalculationOutputSpec output,
        bool isEnabled,
        IGenericConfiguration? typedConfiguration = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.CreateCalculationStarted(_logger, name);

            var build = BuildAggregate(Guid.Empty, name, description, calculationEntityType, inputs, output, isEnabled, typedConfiguration);
            if (!build.HasSucceeded(out var buildValue))
                return build.PassUp<ICalculationEntity>();

            var saveResult = await _provider
                .Save(buildValue!, CalculationEntityDomain, calculationEntityType, name, cancellationToken)
                .ConfigureAwait(false);
            if (!saveResult.IsSuccess)
                return saveResult.PassUp<ICalculationEntity>();

            // Save writes the domain row and the implementation together and hands back neither: the
            // domain row's id is minted inside it. Read the member back by the name it was written
            // under to return what was actually persisted.
            var saved = await _provider.Get(name, cancellationToken).ConfigureAwait(false);
            if (!saved.HasSucceeded(out var savedValue))
                return saved.PassUp<ICalculationEntity>();

            if (savedValue is null)
                return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationNotFound(_logger, name));

            CalculationEntityLog<CalculationEntityService>.CreateCalculationSucceeded(_logger, name, savedValue.Id);
            return Result<ICalculationEntity>.Succeeded(MapToEntity(savedValue));
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.CreateCalculationFailed(_logger, ex, name));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ICalculationEntity>> UpdateCalculation(
        Guid id,
        string name,
        string? description,
        string calculationEntityType,
        IReadOnlyList<CalculationInput> inputs,
        CalculationOutputSpec output,
        bool isEnabled,
        IGenericConfiguration? typedConfiguration = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.UpdateCalculationStarted(_logger, id);

            var build = BuildAggregate(id, name, description, calculationEntityType, inputs, output, isEnabled, typedConfiguration);
            if (!build.HasSucceeded(out var buildValue))
                return build.PassUp<ICalculationEntity>();

            var saveResult = await _provider
                .Update(buildValue!, CalculationEntityDomain, calculationEntityType, name, cancellationToken)
                .ConfigureAwait(false);
            if (!saveResult.IsSuccess)
                return saveResult.PassUp<ICalculationEntity>();

            // Save hands back nothing; the member is read back under the name it was written under.
            var saved = await _provider.Get(name, cancellationToken).ConfigureAwait(false);
            if (!saved.HasSucceeded(out var savedValue))
                return saved.PassUp<ICalculationEntity>();

            if (savedValue is null)
                return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationNotFound(_logger, name));

            CalculationEntityLog<CalculationEntityService>.UpdateCalculationSucceeded(_logger, id);
            return Result<ICalculationEntity>.Succeeded(MapToEntity(savedValue));
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.UpdateCalculationFailed(_logger, ex, id));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DeleteCalculation(
        Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.DeleteCalculationStarted(_logger, id);

            var deleteResult = await _provider.Delete(id, cancellationToken).ConfigureAwait(false);
            if (!deleteResult.IsSuccess)
                return deleteResult;

            CalculationEntityLog<CalculationEntityService>.DeleteCalculationSucceeded(_logger, id);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.DeleteCalculationFailed(_logger, ex, id));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> ExecuteCalculation(
        string calculationName,
        ICalculationContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationEntityLog<CalculationEntityService>.ExecuteCalculationStarted(_logger, calculationName);

            var entityResult = await GetCalculation(calculationName, cancellationToken).ConfigureAwait(false);
            if (!entityResult.HasSucceeded(out var entityResultValue))
                return entityResult.PassUp<string>();

            var entity = entityResultValue!;
            var entityType = CalculationEntityTypes.ByName(entity.CalculationEntityType);
            if (entityType == CalculationEntityTypes.NotFound)
            {
                return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationValidationFailed(
                        _logger,
                        calculationName,
                        $"Unknown calculation entity type '{entity.CalculationEntityType}'"));
            }

            var inputsResult = await _inputResolver.Resolve(entity.Inputs, context, cancellationToken).ConfigureAwait(false);
            if (!inputsResult.HasSucceeded(out var inputs))
                return inputsResult.PassUp<string>();

            var executeResult = await entityType.Execute(entity, inputs!, context, cancellationToken).ConfigureAwait(false);
            if (executeResult.IsFailure)
                return executeResult;

            CalculationEntityLog<CalculationEntityService>.ExecuteCalculationSucceeded(_logger, calculationName);
            return executeResult;
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationEntityLog<CalculationEntityService>.ExecuteCalculationFailed(_logger, ex, calculationName));
        }
    }

    [ReturnsResultCodes(21002, 21022, 21028, 21029, 41000)]
    private Result<ICalculationEntityImplementationConfiguration> BuildAggregate(
        Guid id,
        string name,
        string? description,
        string calculationEntityType,
        IReadOnlyList<CalculationInput> inputs,
        CalculationOutputSpec output,
        bool isEnabled,
        IGenericConfiguration? typedConfiguration)
    {
        if (CalculationEntityTypes.ByName(calculationEntityType) == CalculationEntityTypes.NotFound)
            return Failure.From(CalculationEntityLog<CalculationEntityService>.TypedConfigurationSaveUnknownType(_logger, calculationEntityType));

        foreach (var input in inputs)
        {
            if (input.Kind is null)
                return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationValidationFailed(
                        _logger, input.InputAlias, "Calculation input Kind is required"));

            // An update that keeps the stored inputs would write a removed kind back under no name.
            if (input.Kind == CalculationInputKinds.NotFound)
                return Failure.From(CalculationEntityLog<CalculationEntityService>.InputKindNotRead(_logger, input.InputAlias));
        }

        if (typedConfiguration is null)
            return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationValidationFailed(
                    _logger, name,
                    $"Calculation entity type '{calculationEntityType}' requires its typed configuration; the implementation is the record that is written"));

        if (typedConfiguration is not ICalculationEntityImplementationConfiguration typed)
            return Failure.From(CalculationEntityLog<CalculationEntityService>.CalculationValidationFailed(
                    _logger, name,
                    $"Typed configuration '{typedConfiguration.GetType().Name}' does not implement ICalculationTypedConfiguration"));

        if (string.IsNullOrWhiteSpace(output.ResultDataTypeName))
            return Failure.From(CalculationEntityLog<CalculationEntityService>.ResultDataTypeMissing(_logger, name));

        if (inputs.Count == 0)
            return Failure.From(CalculationEntityLog<CalculationEntityService>.NoInputDeclared(_logger, name));

        typed.Id = id;
        typed.Name = name;
        typed.Description = description;
        typed.CalculationSource = CalculationSourceTypes.Configuration.Name;
        typed.OutputDataSetName = output.OutputDataSetName;
        typed.ResultFieldName = output.ResultFieldName;
        typed.ResultDataTypeName = output.ResultDataTypeName;
        typed.IsEnabled = isEnabled;
        // Each implementation holds its inputs in its own table, so it builds them as its own type.
        typed.ReplaceInputs(inputs);

        return Result<ICalculationEntityImplementationConfiguration>.Succeeded(typed);
    }

    private static CalculationEntity MapToEntity(ICalculationEntityImplementationConfiguration config)
    {
        var output = new CalculationOutputSpec
        {
            OutputDataSetName = config.OutputDataSetName ?? string.Empty,
            ResultFieldName = config.ResultFieldName ?? string.Empty,
            ResultDataTypeName = config.ResultDataTypeName
        };

        // Why the collection and not the record's own name: the kind is what the domain row named,
        // and the type collection is what maps a configuration type back to that name.
        var kind = CalculationEntityTypes.All()
            .FirstOrDefault(t => t.ConfigurationType == config.GetType());

        return new CalculationEntity
        {
            Id = config.Id,
            Name = config.Name,
            Description = config.Description,
            CalculationEntityType = kind?.Name ?? string.Empty,
            CalculationSource = config.CalculationSource,
            Inputs = config.Inputs.Select(MapInputRecordToModel).ToList(),
            Steps = config.Steps.Cast<IGenericConfiguration>().ToList(),
            Output = output,
            IsEnabled = config.IsEnabled,
            TypedConfiguration = config
        };
    }

    private static CalculationInput MapInputRecordToModel(CalculationInputConfigurationBase record)
    {
        return new CalculationInput
        {
            Kind = CalculationInputKinds.ByName(record.InputKind),
            DataSetName = record.DataSetName,
            InputAlias = record.InputAlias
        };
    }
}
