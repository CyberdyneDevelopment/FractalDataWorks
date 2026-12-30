using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// An operator of the value rule: how it compares the actual value of a field with the comparison value.
/// </summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface INotificationValueOperator : ITypeOption<int, NotificationValueOperatorBase>
{
    /// <summary>
    /// Compares the actual value with the comparison value.
    /// </summary>
    /// <param name="ruleName">The name of the rule that asks, which a refusal states.</param>
    /// <param name="actualValue">The value the watched thing reports.</param>
    /// <param name="comparisonValue">The value the rule compares with.</param>
    /// <param name="logger">The logger a failure writes its line to.</param>
    /// <returns>Success with whether the operator holds, or a coded failure when it cannot say.</returns>
    Result<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger);
}
