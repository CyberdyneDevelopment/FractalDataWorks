using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Endpoints;

/// <summary>
/// Base endpoint for getting a notification configuration by name: <c>POST /notifications/get</c>, its name in
/// the body (FDW-978).
/// </summary>
public abstract class GetNotificationEndpointBase : CrudGetEndpointBase<NotificationNameRequest, NotificationDetailDto>
{
    private readonly INotificationConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="GetNotificationEndpointBase"/> class.</summary>
    protected GetNotificationEndpointBase(ILogger<GetNotificationEndpointBase> logger, INotificationConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "notifications";

    /// <summary>Gets whether the notification is read by POST with its name in the body: it is.</summary>
    protected override bool ReadByBody => true;

    /// <inheritdoc />
    protected override string EndpointSummary => "Get notification by name";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(NotificationNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<NotificationDetailDto?>> FindByIdentifier(NotificationNameRequest request, CancellationToken ct)
    {
        NotificationEndpointLog<CrudGetEndpointBase<NotificationNameRequest, NotificationDetailDto>>.GettingNotification(Logger, request.Name);

        var notificationResult = await _provider.Get(request.Name, ct).ConfigureAwait(false);

        // A failed read is passed up with its own code; only a notification that is not there answers with no value, which is the not-found answer (FDW-8952).
        if (notificationResult.IsNone)
        {
            NotificationEndpointLog<CrudGetEndpointBase<NotificationNameRequest, NotificationDetailDto>>.NotificationNotFound(Logger, request.Name);
            return Result<NotificationDetailDto?>.NoValue();
        }

        if (!notificationResult.HasSucceeded(out var notificationValue) || notificationValue is null)
        {
            return notificationResult.PassUp<NotificationDetailDto?>();
        }

        return Result<NotificationDetailDto?>.Succeeded(NotificationMapper.ToDetail(notificationValue));
    }
}
