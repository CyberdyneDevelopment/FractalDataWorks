using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Base class of the standard option of a failure band: it passes the failure up as the caller's type (FDW-5475).
/// </summary>
/// <remarks>
/// Why one base for the fourteen: the standard handling of a band is the same, and the band changes only which codes reach it.
/// What a caller does differently comes in with the call, in the <see cref="ResultContext"/>.
/// </remarks>
public abstract class BandResultTypeBase : ResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="BandResultTypeBase"/> class.</summary>
    /// <param name="band">The band the option handles, 2 to 15.</param>
    /// <param name="name">The option's name.</param>
    protected BandResultTypeBase([TypeOptionId] int band, string name)
        : base(band, name)
    {
    }

    /// <inheritdoc/>
    /// <remarks>Why the band's category: a band's answer is declared once, on its category, which the band option reads.</remarks>
    public override int HttpStatus => ResultCategories.ById(Id).HttpStatus;

    /// <inheritdoc/>
    public override string ClientMessage => ResultCategories.ById(Id).ClientMessage;

    /// <inheritdoc/>
    public override string? ClientAction => ResultCategories.ById(Id).ClientAction;

    /// <inheritdoc/>
    public override bool IsRetryable => ResultCategories.ById(Id).IsRetryable;

    /// <summary>
    /// Passes the received failure up as the caller's type, with its messages, cause and details, then the caller's details and message.
    /// </summary>
    /// <remarks>
    /// A success is not a failure to pass up: <see cref="Result.PassUp{TOther}"/> refuses it with <see cref="SuccessPassedUp"/>, so the caller
    /// learns it handed over a result that did not fail.
    /// </remarks>
    /// <inheritdoc/>
    [ReturnsResultCodes(SuccessPassedUp.ResultCode)]
    [ReturnsCodesOfArgument(nameof(received))]
    public override Result<T> Process<T>(Result received, ResultContext context)
    {
        // Why kept: ByCode(received.ResultCode()) sends a success to NotFound, never here, but a host may call a band option directly with a
        // success, and Caused throws for a success. PassUp refuses it with SuccessPassedUp (91010), where 1.x answered the success itself.
        if (received.IsSuccess)
        {
            return received.PassUp<T>();
        }

        var withDetails = context.Details is null ? received : received.WithDetails(context.Details);
        return (context.Message is null ? withDetails : withDetails.Caused(context.Message)).PassUp<T>();
    }
}
