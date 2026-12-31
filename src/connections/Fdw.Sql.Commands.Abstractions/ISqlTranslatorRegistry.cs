using System;
using System.Collections.Generic;
using Fdw.Results;

namespace Fdw.Sql.Commands.Abstractions;

/// <summary>Lookup-by-command-type translator registry.</summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(60000, 69999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface ISqlTranslatorRegistry
{
    /// <summary>Register every translator instance produced by DI.</summary>
    void RegisterAll(IEnumerable<ISqlCommandTranslator> translators);

    /// <summary>Get the translator registered for a command type.</summary>
    Result<ISqlCommandTranslator> GetTranslator(Type commandType);
}
