using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.EtlMappers.Abstractions;
using Fdw.Services.EtlMappers.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Services.EtlMappers;
using Fdw.Services;
using Fdw;

namespace Fdw.Services.EtlMappers.Dynamic;

/// <summary>
/// Factory for creating dynamic struct mapper instances.
/// </summary>
public sealed class DynamicStructMapperFactory
    : IEtlRowMapperFactory<DynamicStructMapper, DynamicStructMapperConfiguration>,
      IEtlRowMapperFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<DynamicStructMapperFactory> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DynamicStructMapperFactory"/> class.
    /// </summary>
    /// <param name="loggerFactory">The logger factory.</param>
    public DynamicStructMapperFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<DynamicStructMapperFactory>();
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91002, 91004, 91010)]
    public Result<DynamicStructMapper> Create(DynamicStructMapperConfiguration configuration)
    {
        var resolved = Resolve(configuration);
        if (!resolved.HasSucceeded(out var resolvedValue)) return resolved.PassUp<DynamicStructMapper>();

        try
        {
            var mapper = new DynamicStructMapper(
                _loggerFactory.CreateLogger<DynamicStructMapper>(),
                resolvedValue!);

            return Result<DynamicStructMapper>.Succeeded(mapper);
        }
        catch (System.Exception ex)
        {
            return Failure.From(EtlRowMapperLog<DynamicStructMapperFactory>.MapperCreationFailed(_logger, "Dynamic", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91002, 91004, 91010)]
    Result<IEtlRowMapper> IEtlRowMapperFactory.Create(EtlRowMapperConfiguration configuration)
    {
        if (configuration is DynamicStructMapperConfiguration dynamicConfig)
        {
            var result = Create(dynamicConfig);
            // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
            return result.HasSucceeded(out var resultValue) && resultValue is not null
                ? Result<IEtlRowMapper>.Succeeded(resultValue)
                : result.PassUp<IEtlRowMapper>();
        }

        // A configuration of another mapper type: its own name and pooling values are kept, and what it cannot state for this type is the
        // type's declared value (FDW-3956).
        var defaultConfig = new DynamicStructMapperConfiguration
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

    // Each value the configuration leaves out takes the Dynamic type's declared value, or a host's override of it (FDW-3956).
    [ReturnsResultCodes(91004, 91010)]
    private Result<DynamicStructMapperConfiguration> Resolve(DynamicStructMapperConfiguration configuration)
    {
        // Why the type itself and not EtlRowMapperTypes.ByName: the option restricts itself to its own compilation, so the collection may not
        // hold it; its declared values and a host's override (kept by its type name) are the same either way.
        var type = new DynamicStructMapperType();
        var pooling = EtlRowMapperDefaults.Resolve(configuration.EnablePooling, type, nameof(configuration.EnablePooling), _logger);
        if (!pooling.HasSucceeded(out var poolingValue)) return pooling.PassUp<DynamicStructMapperConfiguration>();

        var poolSize = EtlRowMapperDefaults.Resolve(configuration.MaxPoolSize, type, nameof(configuration.MaxPoolSize), _logger);
        if (!poolSize.HasSucceeded(out var poolSizeValue)) return poolSize.PassUp<DynamicStructMapperConfiguration>();

        var compiled = EtlRowMapperDefaults.Resolve(configuration.UseCompiledExpressions, type, nameof(configuration.UseCompiledExpressions), _logger);
        if (!compiled.HasSucceeded(out var compiledValue)) return compiled.PassUp<DynamicStructMapperConfiguration>();

        var cached = EtlRowMapperDefaults.Resolve(configuration.CacheCompiledDelegates, type, nameof(configuration.CacheCompiledDelegates), _logger);
        if (!cached.HasSucceeded(out var cachedValue)) return cached.PassUp<DynamicStructMapperConfiguration>();

        return Result<DynamicStructMapperConfiguration>.Succeeded(new DynamicStructMapperConfiguration
        {
            Id = configuration.Id,
            Name = configuration.Name,
            EnablePooling = poolingValue,
            MaxPoolSize = poolSizeValue,
            UseCompiledExpressions = compiledValue,
            CacheCompiledDelegates = cachedValue,
        });
    }
}
