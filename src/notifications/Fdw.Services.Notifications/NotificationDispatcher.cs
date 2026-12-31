using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Logging;
using Fdw.Services.Notifications.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications;

/// <summary>
/// Dispatcher that routes notification requests to the appropriate channel services.
/// </summary>
public sealed class NotificationDispatcher : INotificationDispatcher
{
    private readonly IReadOnlyDictionary<string, INotificationService> _services;
    private readonly ILogger<NotificationDispatcher> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationDispatcher"/> class.
    /// </summary>
    /// <param name="services">The registered notification services.</param>
    /// <param name="logger">The logger instance.</param>
    public NotificationDispatcher(
        IEnumerable<INotificationService> services,
        ILogger<NotificationDispatcher> logger)
    {
        _logger = logger;
        _services = services.ToDictionary(
            s => s.Channel.Name,
            s => s,
            StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<INotificationResult>> Send(
        INotificationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_services.TryGetValue(request.ChannelName, out var service))
        {
            return Failure.From(NotificationResultCodes.ByName("ChannelNotFound"),
                _logger, ResultDetails.Create().With("ChannelName", request.ChannelName));
        }

        var validationResult = service.Validate(request);
        if (validationResult.IsFailure)
        {
            return validationResult.Chain(NotificationResultCodes.ByName("ValidationFailed"), _logger,
                ResultDetails.Create().With("Message", validationResult.FailureReason().Message)).PassUp<INotificationResult>();
        }

        if (!validationResult.IsSuccess)
        {
            return validationResult.PassUp<INotificationResult>();
        }

        NotificationLogger<NotificationDispatcher>.SendingNotification(_logger, request.ChannelName, request.Recipients.Count);

        var result = await service.Send(request, cancellationToken).ConfigureAwait(false);

        if (result.HasSucceeded(out _))
        {
            NotificationLogger<NotificationDispatcher>.NotificationSent(_logger, request.RequestId, request.ChannelName);
        }
        else if (result.IsFailure)
        {
            NotificationLogger<NotificationDispatcher>.NotificationFailed(_logger, request.RequestId, request.ChannelName, result.FailureReason().Message);
        }

        return result;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public async Task<Result<IEnumerable<INotificationResult>>> SendBatch(
        IEnumerable<INotificationRequest> requests,
        CancellationToken cancellationToken = default)
    {
        var requestList = requests.ToList();
        NotificationLogger<NotificationDispatcher>.SendingBatch(_logger, requestList.Count);

        var results = new List<INotificationResult>();
        var successCount = 0;
        var failCount = 0;

        foreach (var request in requestList)
        {
            // A batch its caller cancelled is returned as a cancel, never as a success holding the part sent before it (FDW-6066).
            if (cancellationToken.IsCancellationRequested)
            {
                return Cancelled.From(NotificationLogger<NotificationDispatcher>.BatchCancelled(_logger, results.Count, requestList.Count));
            }

            var result = await Send(request, cancellationToken).ConfigureAwait(false);
            if (result.HasSucceeded(out var resultValue) && resultValue != null)
            {
                results.Add(resultValue);
                if (resultValue.IsSuccess)
                {
                    successCount++;
                }
                else
                {
                    failCount++;
                }
            }
            else
            {
                results.Add(NotificationResult.Failed(request.RequestId, result));
                failCount++;
            }
        }

        NotificationLogger<NotificationDispatcher>.BatchComplete(_logger, successCount, failCount);

        return Result<IEnumerable<INotificationResult>>.Succeeded(results);
    }

    /// <inheritdoc/>
    public bool IsChannelAvailable(string channelName)
    {
        return _services.ContainsKey(channelName);
    }

    /// <inheritdoc/>
    public IEnumerable<INotificationChannel> GetAvailableChannels()
    {
        return _services.Values.Select(s => s.Channel);
    }
}
