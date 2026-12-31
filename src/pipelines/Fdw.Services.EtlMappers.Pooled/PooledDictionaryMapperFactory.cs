using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.EtlMappers.Abstractions;
using Fdw.Services.EtlMappers.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Services.EtlMappers;
using Fdw.Services;
using Fdw;

namespace Fdw.Services.EtlMappers.Pooled;

/// <summary>
/// Factory for creating pooled dictionary mapper instances.
/// </summary>
public sealed class PooledDictionaryMapperFactory
    : IEtlRowMapperFactory<PooledDictionaryMapper, PooledDictionaryMapperConfiguration>,
      IEtlRowMapperFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<PooledDictionaryMapperFactory> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PooledDictionaryMapperFactory"/> class.
    /// </summary>
    /// <param name="loggerFactory">The logger factory.</param>
    public PooledDictionaryMapperFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<PooledDictionaryMapperFactory>();
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91002, 91004, 91010)]
    public Result<PooledDictionaryMapper> Create(PooledDictionaryMapperConfiguration configuration)
    {
        var resolved = Resolve(configuration);
        if (!resolved.HasSucceeded(out var resolvedValue)) return resolved.PassUp<PooledDictionaryMapper>();

        try
        {
            var mapper = new PooledDictionaryMapper(
                _loggerFactory.CreateLogger<PooledDictionaryMapper>(),
                resolvedValue!);

            return Result<PooledDictionaryMapper>.Succeeded(mapper);
        }
        catch (System.Exception ex)
        {
            return Failure.From(EtlRowMapperLog<PooledDictionaryMapperFactory>.MapperCreationFailed(_logger, "Pooled", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91002, 91004, 91010)]
    Result<IEtlRowMapper> IEtlRowMapperFactory.Create(EtlRowMapperConfiguration configuration)
    {
        if (configuration is PooledDictionaryMapperConfiguration pooledConfig)
        {
            var result = Create(pooledConfig);
            // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
            return result.HasSucceeded(out var resultValue) && resultValue is not null
                ? Result<IEtlRowMapper>.Succeeded(resultValue)
                : result.PassUp<IEtlRowMapper>();
        }

        // A configuration of another mapper type: its own name and pooling values are kept, and what it cannot state for this type is the
        // type's declared value (FDW-3956).
        var defaultConfig = new PooledDictionaryMapperConfiguration
        {
            Name = configuration.Name,
            EnablePooling = configuration.EnablePooling,
            MaxPoolSize = configuration.MaxPoolSize
        };

        var defaultResult = Create(defaultConfig);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return defaultResult.HasSucceeded(out var defaultResultValue) && defaultResultValue is not null
            ? Result<IEtlRowMapper>.Succeeded(defaultResultValue)
            : defaultResult.PassUp<IEtlRowMapper>();
    }

    // Each value the configuration leaves out takes the Pooled type's declared value, or a host's override of it (FDW-3956).
    [ReturnsResultCodes(91004, 91010)]
    private Result<PooledDictionaryMapperConfiguration> Resolve(PooledDictionaryMapperConfiguration configuration)
    {
        // Why the type itself and not EtlRowMapperTypes.ByName: the option restricts itself to its own compilation, so the collection may not
        // hold it; its declared values and a host's override (kept by its type name) are the same either way.
        var type = new PooledDictionaryMapperType();
        var pooling = EtlRowMapperDefaults.Resolve(configuration.EnablePooling, type, nameof(configuration.EnablePooling), _logger);
        if (!pooling.HasSucceeded(out var poolingValue)) return pooling.PassUp<PooledDictionaryMapperConfiguration>();

        var poolSize = EtlRowMapperDefaults.Resolve(configuration.MaxPoolSize, type, nameof(configuration.MaxPoolSize), _logger);
        if (!poolSize.HasSucceeded(out var poolSizeValue)) return poolSize.PassUp<PooledDictionaryMapperConfiguration>();

        var dictionarySize = EtlRowMapperDefaults.Resolve(configuration.MaxDictionarySize, type, nameof(configuration.MaxDictionarySize), _logger);
        if (!dictionarySize.HasSucceeded(out var dictionarySizeValue)) return dictionarySize.PassUp<PooledDictionaryMapperConfiguration>();

        return Result<PooledDictionaryMapperConfiguration>.Succeeded(new PooledDictionaryMapperConfiguration
        {
            Id = configuration.Id,
            Name = configuration.Name,
            EnablePooling = poolingValue,
            MaxPoolSize = poolSizeValue,
            MaxDictionarySize = dictionarySizeValue,
        });
    }
}
