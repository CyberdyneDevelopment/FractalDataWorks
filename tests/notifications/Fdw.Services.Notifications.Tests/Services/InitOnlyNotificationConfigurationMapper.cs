using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Tests.Services;

/// <summary>
/// The mapper of <see cref="InitOnlyNotificationConfiguration"/>, written by hand as the generator writes one: <c>Channel</c> is init-only, so it answers the failure the
/// base states, and <c>Severity</c> is set (NotificationSettingsInitOnlyTests, FDW-8590).
/// </summary>
[TypeOption(typeof(PocoMapperCollection), "InitOnlyNotificationConfiguration")]
public sealed class InitOnlyNotificationConfigurationMapper : PocoMapperBase
{
    /// <summary>Initializes a new instance of the <see cref="InitOnlyNotificationConfigurationMapper"/> class.</summary>
    public InitOnlyNotificationConfigurationMapper()
        : base(typeof(InitOnlyNotificationConfiguration).FullName!, typeof(InitOnlyNotificationConfiguration))
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<IChildCascadeDescriptor> CascadeChildren => [];

    /// <inheritdoc/>
    public override IReadOnlyList<string> InitOnlyPropertyNames => [nameof(InitOnlyNotificationConfiguration.Channel)];

    /// <inheritdoc/>
    public override IGenericResult<object> MapFromReader(DbDataReader reader, IStorageContainer container, ILogger logger) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override IGenericResult<object> MapFromDictionary(IDictionary<string, object?> data, ILogger logger) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override IReadOnlyList<string> GetPropertyNames() => [nameof(InitOnlyNotificationConfiguration.Channel), nameof(InitOnlyNotificationConfiguration.Severity)];

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object?> MapToParameters(object instance) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override IGenericResult SetValue(object instance, string columnName, object? value)
    {
        switch (columnName)
        {
            case nameof(InitOnlyNotificationConfiguration.Channel):
                return NotSettable(columnName);
            case nameof(InitOnlyNotificationConfiguration.Severity):
                ((InitOnlyNotificationConfiguration)instance).Severity = (string)value!;
                break;
            default:
                break;
        }

        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public override IList CreateList() => new List<InitOnlyNotificationConfiguration>();

    /// <inheritdoc/>
    public override Array CreateArray(int length) => new InitOnlyNotificationConfiguration[length];

    /// <inheritdoc/>
    public override IGenericConfiguration? GetTypedBody(object parent) => null;

    /// <inheritdoc/>
    public override void SetTypedBody(object parent, IGenericConfiguration? body) => throw new NotSupportedException();
}
