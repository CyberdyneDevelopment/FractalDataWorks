using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// The result types: what handles a failure a caller received, found by the failure's result code (FDW-5475).
/// </summary>
/// <remarks>
/// <para>
/// A caller dispatches with <c>ResultTypes.ByCode(received.ResultCode()).Process&lt;T&gt;(received, context)</c>; <c>ResultCode()</c> gives a
/// failure's failure code and a cancel's own code (FDW-6063). An option's Id is the one code it handles (10000 or more) or the one band it
/// handles (1 to 15), so <see cref="ByCode"/> tries the code, then the
/// code's band. A code that reaches no option comes back as the collection's own <see cref="ResultTypes.NotFound"/>, whose
/// <see cref="IResultType.Process{T}"/> returns a failure; the generated stand-in would return <see langword="null"/>.
/// </para>
/// <para>
/// This is the one shared collection, with the standard option of each failure band. A domain can be given its own collection later
/// without changing the shape of a call site.
/// </para>
/// </remarks>
[TypeCollection(typeof(ResultTypeBase), typeof(IResultType), typeof(ResultTypes))]
[ExcludeFromCodeCoverage]
public abstract partial class ResultTypes : TypeCollectionBase<ResultTypeBase, IResultType>
{
    // Why 10000: a code divided by 10000 is its band, and the lowest code, 10000, is band 1's first.
    private const int BandSize = 10000;

    /// <summary>
    /// Gets the option that handles a failure with the given result code: the option for the code itself, then the option for the
    /// code's band.
    /// </summary>
    /// <param name="code">The received result's code, from <c>ResultCode()</c>.</param>
    /// <returns>
    /// The option for the code; else the option for its band; else <see cref="NotFound"/>, which is also what no number
    /// (<see langword="null"/>) and a number below 10000 (a band number is not a code) give.
    /// </returns>
    public static IResultType ByCode(int? code)
    {
        if (code is not { } number || number < BandSize)
        {
            return NotFound;
        }

        var option = ById(number);
        return ReferenceEquals(option, NotFound) ? ById(number / BandSize) : option;
    }

    private sealed partial class NotFoundResultTypes
    {
        /// <inheritdoc/>
        /// <remarks>A code no option handles is one nobody declared an answer for: the server's own fault, 500.</remarks>
        public override int HttpStatus => 500;

        /// <inheritdoc/>
        public override string ClientMessage => "An unexpected error occurred";

        /// <inheritdoc/>
        public override string? ClientAction => "Contact your administrator";

        /// <inheritdoc/>
        public override bool IsRetryable => false;

        /// <summary>Gives the failure that says why no option handled the received failure.</summary>
        /// <remarks>
        /// A failure that declares a number reaches here because no option handles the number or its band; one that declares none
        /// reaches here because there is no number to look up. They are two failures, each with its own message.
        /// </remarks>
        /// <inheritdoc/>
        [ReturnsResultCodes(NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode)]
        public override Result<T> Process<T>(Result received, ResultContext context) =>
            received.FailureResultCode() is { } code
                ? Failure.From(NoResultTypeForCode.Message(code))
                : Failure.From(NoResultCodeDeclared.Message(received.CurrentMessage ?? string.Empty));
    }
}
