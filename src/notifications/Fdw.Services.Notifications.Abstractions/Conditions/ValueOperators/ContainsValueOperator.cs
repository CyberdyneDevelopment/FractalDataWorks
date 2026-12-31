using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value holds the comparison value somewhere in it, letter case counted.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "Contains", RestrictToCurrentCompilation = true)]
public sealed class ContainsValueOperator : NotificationValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContainsValueOperator"/> class.
    /// </summary>
    public ContainsValueOperator()
        : base("Contains")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Result<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger) =>
        Result<bool>.Succeeded(actualValue.Contains(comparisonValue));
}
