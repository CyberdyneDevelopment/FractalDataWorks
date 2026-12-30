using System.Collections.Generic;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>One statement of a maintenance command, in the language of the database (FDW-10372).</summary>
/// <param name="Text">The statement.</param>
/// <param name="Parameters">The values of its named parameters.</param>
public sealed record MaintenanceStatement(string Text, IReadOnlyList<ScriptParameter> Parameters);
