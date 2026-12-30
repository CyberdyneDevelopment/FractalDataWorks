using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value differs from the comparison value, letter case counted.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "NotEqual", RestrictToCurrentCompilation = true)]
public sealed class NotEqualValueOperator : NotificationValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotEqualValueOperator"/> class.
    /// </summary>
    public NotEqualValueOperator()
        : base("NotEqual")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Result<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger) =>
        Result<bool>.Succeeded(!string.Equals(actualValue, comparisonValue, StringComparison.Ordinal));
}
