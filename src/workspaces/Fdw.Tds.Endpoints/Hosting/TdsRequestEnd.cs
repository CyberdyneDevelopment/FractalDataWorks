using Fdw.Protocols.Tds;
using Fdw.Results;
using Fdw.Tds.Endpoints.Logging;
using Fdw.Tds.Endpoints.Sql;

namespace Fdw.Tds.Endpoints.Hosting;

/// <summary>
/// Writes how a request ends: a success with its DONE, a failure with its ERROR and a DONE that says so, and a request the client's
/// attention cancelled with the DONE that acknowledges the attention and no error, as SQL Server ends one (FDW-6830).
/// </summary>
public static class TdsRequestEnd
{
    /// <summary>Ends a request with its outcome.</summary>
    /// <param name="context">The request.</param>
    /// <param name="outcome">How the request ended.</param>
    /// <param name="doneToken">The DONE token a success or a failure ends with: DONE, or DONEPROC for an RPC.</param>
    /// <remarks>
    /// Why the outcome's status decides: a success and a failure have their own answers, and an outcome that is neither is a cancel,
    /// which is not an error to the client. It is answered with DONE_ATTN, and <see cref="SqlExecutionContext.AttentionAcknowledged"/>
    /// says so to the connection, which then owes the client no separate acknowledgement.
    /// </remarks>
    public static void End(SqlExecutionContext context, Result outcome, byte doneToken)
    {
        if (outcome.IsSuccess)
        {
            TdsTokenWriter.Done(context.Response.Payload, doneToken, TransactionBit(context), 0, 0);
            return;
        }

        if (outcome.IsFailure)
        {
            Fail(context, outcome, doneToken);
            return;
        }

        TdsEndpointLog<TdsListener>.AttentionReceived(context.Logger, context.Session.SessionId);
        TdsTokenWriter.Done(context.Response.Payload, TdsTokenTypes.Done, TdsDoneStatus.Attention, 0, 0);
        context.AttentionAcknowledged = true;
    }

    /// <summary>Ends a request with the error its failure carries and a DONE that says so.</summary>
    /// <param name="context">The request.</param>
    /// <param name="failure">The failed result.</param>
    /// <param name="doneToken">The DONE token the request ends with.</param>
    public static void Fail(SqlExecutionContext context, Result failure, byte doneToken)
    {
        TdsErrors.Write(context, failure, 1);
        TdsTokenWriter.Done(context.Response.Payload, doneToken, (ushort)(TdsDoneStatus.Error | TransactionBit(context)), 0, 0);
    }

    private static ushort TransactionBit(SqlExecutionContext context)
        => context.Session.TransactionCount > 0 ? TdsDoneStatus.InTransaction : TdsDoneStatus.Final;
}
