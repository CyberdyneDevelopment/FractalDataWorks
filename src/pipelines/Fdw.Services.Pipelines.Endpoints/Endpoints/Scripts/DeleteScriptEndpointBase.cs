using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Scripts;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Deletes a stored SQL script (FDW-1442).</summary>
public abstract class DeleteScriptEndpointBase : CrudDeleteEndpointBase<ScriptNameRequest>
{
    private readonly ScriptConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="DeleteScriptEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The stored scripts.</param>
    protected DeleteScriptEndpointBase(ILogger<DeleteScriptEndpointBase> logger, ScriptConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "scripts";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(ScriptNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(ScriptNameRequest request, CancellationToken ct)
    {
        var existing = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        return !existing.HasSucceeded(out var existingValue) ? existing.PassUp<bool>() : Result<bool>.Succeeded(existingValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(ScriptNameRequest request, CancellationToken ct)
    {
        var existing = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
            return existing.PassUp();

        return existingValue is { } found
            ? await _provider.Delete(found.Id, ct).ConfigureAwait(false)
            : Result.Succeeded();
    }
}
