using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Scripts;
using Fdw.Services.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Replaces a stored SQL script (FDW-1442). The write policy is held by the DataEngineer role alone.</summary>
public abstract class UpdateScriptEndpointBase : CrudUpdateEndpointBase<ScriptPayload, ScriptPayload>
{
    private readonly ScriptConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="UpdateScriptEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The stored scripts.</param>
    protected UpdateScriptEndpointBase(ILogger<UpdateScriptEndpointBase> logger, ScriptConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "scripts";

    /// <inheritdoc />
    protected override string Route => "/scripts/{Name}";


    /// <inheritdoc />
    protected override string EndpointSummary => "Replace a stored SQL script";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Replaces the store, kind, text, description and parameters of a stored script with those in the body. The script is refused whole when it cannot be saved.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(ScriptPayload request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ScriptPayload?>> FindForUpdate(ScriptPayload request, CancellationToken ct) =>
        ScriptRead.Find(_provider, request.Name, Logger, ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ScriptPayload>> Update(ScriptPayload request, ScriptPayload existing, CancellationToken ct)
    {
        // A failed read is passed up with its own code; only a script that is not there answers ConfigurationNotFound (FDW-8952).
        var original = (await _provider.Get(request.Name, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ServicesResultCodes.ByName("ConfigurationNotFound"), Logger));
        if (!original.HasSucceeded(out var originalValue))
        {
            return original.PassUp<ScriptPayload>();
        }

        var script = ScriptPayloadReader.Read(request, originalValue!.Id, Logger);
        if (!script.HasSucceeded(out var scriptValue) || scriptValue is null)
        {
            return script.PassUp<ScriptPayload>();
        }

        return await ScriptSave.Update(_provider, scriptValue, Logger, ct).ConfigureAwait(false);
    }
}
