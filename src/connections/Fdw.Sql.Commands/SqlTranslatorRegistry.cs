using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands;

/// <summary>Default <see cref="ISqlTranslatorRegistry"/>: dictionary keyed by command type.</summary>
public sealed class SqlTranslatorRegistry : ISqlTranslatorRegistry
{
    private readonly ConcurrentDictionary<Type, ISqlCommandTranslator> _byCommandType = new();
    private readonly ILogger<SqlTranslatorRegistry> _logger;

    /// <summary>Initializes the registry.</summary>
    /// <param name="logger">The logger a lookup that finds no translator writes its line to.</param>
    public SqlTranslatorRegistry(ILogger<SqlTranslatorRegistry>? logger = null)
    {
        _logger = logger ?? NullLogger<SqlTranslatorRegistry>.Instance;
    }

    /// <inheritdoc/>
    public void RegisterAll(IEnumerable<ISqlCommandTranslator> translators)
    {
        foreach (var t in translators)
        {
            _byCommandType[t.CommandType] = t;
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<ISqlCommandTranslator> GetTranslator(Type commandType)
    {
        if (_byCommandType.TryGetValue(commandType, out var t))
            return Result<ISqlCommandTranslator>.Succeeded(t);
        return Failure.From(SqlResultCodes.TranslatorNotFound, _logger,
            ResultDetails.Create("CommandType", commandType.Name));
    }
}
