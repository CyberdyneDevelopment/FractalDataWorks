using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value is the comparison value, letter case counted.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "Equal", RestrictToCurrentCompilation = true)]
public sealed class EqualValueOperator : NotificationValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EqualValueOperator"/> class.
    /// </summary>
    public EqualValueOperator()
        : base("Equal")
    {
    }

    /// <inheritdoc />
    public override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger) =>
        GenericResult<bool>.Success(string.Equals(actualValue, comparisonValue, StringComparison.Ordinal));
}
