using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value begins with the comparison value, letter case counted.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "StartsWith", RestrictToCurrentCompilation = true)]
public sealed class StartsWithValueOperator : NotificationValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StartsWithValueOperator"/> class.
    /// </summary>
    public StartsWithValueOperator()
        : base("StartsWith")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Result<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger) =>
        Result<bool>.Succeeded(actualValue.StartsWith(comparisonValue, StringComparison.Ordinal));
}
