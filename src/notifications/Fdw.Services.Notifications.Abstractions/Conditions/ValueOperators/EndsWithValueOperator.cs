using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value ends with the comparison value, letter case counted.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "EndsWith", RestrictToCurrentCompilation = true)]
public sealed class EndsWithValueOperator : NotificationValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EndsWithValueOperator"/> class.
    /// </summary>
    public EndsWithValueOperator()
        : base("EndsWith")
    {
    }

    /// <inheritdoc />
    public override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger) =>
        GenericResult<bool>.Success(actualValue.EndsWith(comparisonValue, StringComparison.Ordinal));
}
