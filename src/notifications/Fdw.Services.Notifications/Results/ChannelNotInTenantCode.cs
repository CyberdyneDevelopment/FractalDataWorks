using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Notifications.Results;

/// <summary>
/// Neither the tenant nor the platform has a notification channel of the name.
/// </summary>
[TypeOption(typeof(NotificationResultCodes), "ChannelNotInTenant", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ChannelNotInTenantCode : NotificationResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelNotInTenantCode"/> class.
    /// </summary>
    public ChannelNotInTenantCode()
        : base(21006, "ChannelNotInTenant",
            ResultSeverities.ByName("Error"),
            "The tenant '{TenantId}' has no notification channel '{ChannelName}' and the platform shares none of that name",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the channel was refused.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
