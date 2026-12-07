using System;
using System.Globalization;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Base class for the operators that ask which of two values comes first. They compare by type: two numbers as numbers, two texts as text, and a
/// number against a text is refused. A value is a number when it parses as one in the invariant culture.
/// </summary>
public abstract class OrderingValueOperatorBase : NotificationValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OrderingValueOperatorBase"/> class.
    /// </summary>
    /// <param name="name">The name a rule states the operator by.</param>
    protected OrderingValueOperatorBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public sealed override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)
    {
        var actualIsNumber = double.TryParse(actualValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var actualNumber);
        var comparisonIsNumber = double.TryParse(comparisonValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var comparisonNumber);

        if (actualIsNumber != comparisonIsNumber)
        {
            return GenericResult<bool>.Failure(
                NotificationConditionResultCodes.ByName("ConditionValueTypesDiffer"),
                logger,
                ResultDetails.Create("Rule", ruleName, "Operator", Name)
                    .With("Number", actualIsNumber ? "actual value" : "comparison value")
                    .With("Text", actualIsNumber ? "comparison value" : "actual value"));
        }

        return GenericResult<bool>.Success(Holds(actualIsNumber
            ? actualNumber.CompareTo(comparisonNumber)
            : string.Compare(actualValue, comparisonValue, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Whether the operator holds for an order of the actual value against the comparison value.
    /// </summary>
    /// <param name="order">Below zero when the actual value comes first, zero when they are equal, above zero when it comes after.</param>
    /// <returns>Whether the operator holds.</returns>
    protected abstract bool Holds(int order);
}
