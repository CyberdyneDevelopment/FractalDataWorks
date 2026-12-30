using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Base class of the options of <see cref="ResultTypes"/>. An option's Id is the one result code it handles, or the one band it
/// handles (FDW-5475).
/// </summary>
/// <remarks>
/// Why the constructor takes only an id and a name: the collection's NotFound option is built by the generator with default
/// arguments, and a parameter of any other type would reach it as <see langword="null"/>.
/// </remarks>
public abstract class ResultTypeBase : TypeOptionBase<int, ResultTypeBase>, IResultType
{
    /// <summary>Initializes a new instance of the <see cref="ResultTypeBase"/> class.</summary>
    /// <param name="id">The code the option handles (10000 or more), or the band it handles (1 to 15).</param>
    /// <param name="name">The option's name.</param>
    protected ResultTypeBase([TypeOptionId] int id, string name)
        : base(id, name)
    {
    }

    /// <inheritdoc/>
    public abstract int HttpStatus { get; }

    /// <inheritdoc/>
    public abstract string ClientMessage { get; }

    /// <inheritdoc/>
    public abstract string? ClientAction { get; }

    /// <inheritdoc/>
    public abstract bool IsRetryable { get; }

    /// <inheritdoc/>
    [ReturnsResultCodes(SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
    [ReturnsCodesOfArgument(nameof(received))]
    public abstract Result<T> Process<T>(Result received, ResultContext context);
}
