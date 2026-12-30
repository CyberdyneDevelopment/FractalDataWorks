using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Endpoints;

/// <summary>
/// Deletes a notification by name: <c>DELETE /notifications/{Name}</c>, 204 when removed and 404 when there is no such notification.
/// </summary>
/// <remarks>
/// It needs the <c>notifications:delete</c> permission, as every resource's delete needs its own.
/// </remarks>
public abstract class DeleteNotificationEndpointBase : CrudDeleteEndpointBase<NotificationNameRequest>
{
    private readonly INotificationConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="DeleteNotificationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger for the endpoint.</param>
    /// <param name="provider">The notification domain's configuration provider.</param>
    protected DeleteNotificationEndpointBase(ILogger<DeleteNotificationEndpointBase> logger, INotificationConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "notifications";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(NotificationNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(NotificationNameRequest request, CancellationToken ct)
    {
        var existing = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        return !existing.HasSucceeded(out var existingValue) ? existing.PassUp<bool>() : Result<bool>.Succeeded(existingValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(NotificationNameRequest request, CancellationToken ct)
    {
        var existing = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp();
        }

        if (existingValue is null)
        {
            return Failure.From(EndpointLogger<CrudDeleteEndpointBase<NotificationNameRequest>>.ResourceNotFound(Logger, "Notification", request.Name));
        }

        return await _provider.Delete(existingValue.Id, ct).ConfigureAwait(false);
    }
}
