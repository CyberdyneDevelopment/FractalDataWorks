using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>A script connection that keeps the text it runs inside its own database (FDW-10829).</summary>
public interface ILimitsScripts
{
    /// <summary>Checks that a script on this connection is kept inside its database.</summary>
    /// <returns>Success, or the coded refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Result ScriptsAreLimited();
}
