using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Webhooks;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Deletes a webhook trigger (FDW-1884). Its address stops answering at once and its name can be used again.</summary>
public abstract class DeleteWebhookEndpointBase : CrudDeleteEndpointBase<WebhookNameRequest>
{
    private readonly WebhookTriggerConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="DeleteWebhookEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The stored webhook triggers.</param>
    protected DeleteWebhookEndpointBase(ILogger<DeleteWebhookEndpointBase> logger, WebhookTriggerConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "webhooks";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(WebhookNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(WebhookNameRequest request, CancellationToken ct)
    {
        var existing = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        return !existing.HasSucceeded(out var existingValue) ? existing.PassUp<bool>() : Result<bool>.Succeeded(existingValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(WebhookNameRequest request, CancellationToken ct)
    {
        var existing = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
            return existing.PassUp();

        return existingValue is { } found
            ? await _provider.Delete(found.Id, ct).ConfigureAwait(false)
            : Result.Succeeded();
    }
}
