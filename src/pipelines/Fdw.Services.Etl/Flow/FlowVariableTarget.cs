using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Says whether a step may set a name (FDW-1549): it has to be declared in scope, and a parameter the pipeline declared read-only is
/// not set by any step. One place, so every step that keeps a result in a variable refuses the same way.
/// </summary>
public static class FlowVariableTarget
{
    /// <summary>Judges a name a step would set.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="variables">The scope the step runs in.</param>
    /// <param name="step">The step's name, for the message.</param>
    /// <param name="variable">The name the step would set.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success when the step may set the name; a failure naming why not otherwise.</returns>
    [ReturnsResultCodes(20919, 20935)]
    public static Result Check<TOwner>(FlowVariables variables, string step, string variable, ILogger<TOwner> logger)
    {
        if (!variables.IsDeclared(variable))
        {
            return Failure.From(FlowLog<TOwner>.VariableNotDeclared(logger, step, variable));
        }

        return variables.IsReadOnly(variable)
            ? Failure.From(FlowLog<TOwner>.VariableReadOnly(logger, step, variable))
            : Result.Succeeded();
    }
}
