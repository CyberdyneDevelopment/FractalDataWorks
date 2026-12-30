using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Results.Abstractions;

/// <summary>
/// Base class for result status implementations using the CRTP pattern.
/// </summary>
[ExcludeFromCodeCoverage]
public abstract class ResultStatusBase : TypeOptionBase<int, ResultStatusBase>, IResultStatus
{
    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected ResultStatusBase()
        : base(-1, "NotFound")
    {
        IsSuccess = false;
        IsFailure = true;
        RequiresAttention = true;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResultStatusBase"/> class. A status that is not a success is a failure; the
    /// constructor that also takes <c>isFailure</c> is private protected, reached only from this assembly and its friend Fdw.Abstractions,
    /// which declares the result statuses (FDW-8476), so an outside option is a success kind or a failure kind and nothing else.
    /// </summary>
    /// <remarks>
    /// Why this constructor stays: a status option an outside package built before <see cref="IsFailure"/> existed still compiles, and
    /// still reports the failure it always was.
    /// </remarks>
    protected ResultStatusBase(
        int id,
        string name,
        bool isSuccess,
        bool requiresAttention)
        : this(id, name, isSuccess, !isSuccess, requiresAttention)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResultStatusBase"/> class, stating whether it is a failure apart from whether it
    /// is a success (FDW-6060).
    /// </summary>
    /// <remarks>
    /// Why private protected and not protected or internal: a status that is neither a success nor a failure is the cancelled state, a
    /// concept the framework owns and every reader learns by name. An outside option that stated a third state would be read as
    /// something it did not mean. Private protected reaches only a derived type inside this assembly or its friend: Fdw.Abstractions, which
    /// declares the result statuses with the unions since FDW-8476, sees it through <c>InternalsVisibleTo</c>, so its cancelled status can call it
    /// and a derived type in any other assembly cannot.
    /// An abstract type may not have an internal constructor (MA0017), which rules out plain internal.
    /// </remarks>
    /// <param name="id">The status's number.</param>
    /// <param name="name">The status's name.</param>
    /// <param name="isSuccess">Whether the status is a success.</param>
    /// <param name="isFailure">Whether the status is a failure. False with <paramref name="isSuccess"/> false states a cancel.</param>
    /// <param name="requiresAttention">Whether the caller should inspect the messages.</param>
    private protected ResultStatusBase(
        int id,
        string name,
        bool isSuccess,
        bool isFailure,
        bool requiresAttention)
        : base(id, name)
    {
        IsSuccess = isSuccess;
        IsFailure = isFailure;
        RequiresAttention = requiresAttention;
    }

    /// <inheritdoc />
    public bool IsSuccess { get; }

    /// <inheritdoc />
    public bool IsFailure { get; }

    /// <inheritdoc />
    public bool RequiresAttention { get; }
}
