using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions;

/// <summary>
/// Base class for validation rule type TypeOptions.
/// </summary>
/// <remarks>
/// Provides common functionality for validation rule types.
/// Derived classes implement specific validation logic.
/// </remarks>
public abstract class ValidationRuleTypeBase : TypeOptionBase<ValidationRuleTypeBase>, IValidationRuleType
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationRuleTypeBase"/> class.
    /// </summary>
    /// <param name="name">Human-readable name.</param>
    /// <param name="requiresFields">Whether this rule type requires field specifications.</param>
    /// <param name="supportsMultipleFields">Whether this rule type supports multiple fields.</param>
    /// <param name="requiresParameters">Whether this rule type requires parameters.</param>
    /// <param name="requiredParameterNames">Names of required parameters.</param>
    protected ValidationRuleTypeBase(
        string name,
        bool requiresFields,
        bool supportsMultipleFields,
        bool requiresParameters = false,
        IReadOnlyList<string>? requiredParameterNames = null)
        : base(name)
    {
        RequiresFields = requiresFields;
        SupportsMultipleFields = supportsMultipleFields;
        RequiresParameters = requiresParameters;
        RequiredParameterNames = requiredParameterNames ?? [];
    }

    /// <inheritdoc/>
    public bool RequiresFields { get; }

    /// <inheritdoc/>
    public bool SupportsMultipleFields { get; }

    /// <inheritdoc/>
    public bool RequiresParameters { get; }

    /// <inheritdoc/>
    public IReadOnlyList<string> RequiredParameterNames { get; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<ValidationRuleResult>> Validate(
        IReadOnlyDictionary<string, object?> record,
        IReadOnlyList<string> fields,
        IReadOnlyDictionary<string, object?> parameters,
        ILogger logger,
        CancellationToken cancellationToken = default);
}
