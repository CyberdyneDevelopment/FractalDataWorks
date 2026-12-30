using System;
using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Conventions;

namespace Fdw.Results;

/// <summary>
/// Extension methods for creating result messages from exception chains.
/// </summary>
public static class ExceptionResultExtensions
{
    /// <summary>
    /// The result code of every message <see cref="FlattenException"/> makes: 90000, the result-code catalog's Unexpected, which is
    /// what an exception is (FDW-5474, FDW-5557). Its Code stays the exception's type name, which readers of the Code text and of
    /// the log know it by.
    /// </summary>
    public const int FlattenedResultCode = 90000;

    /// <summary>
    /// Creates messages from the full exception chain, flattening AggregateExceptions.
    /// </summary>
    /// <param name="ex">The exception to flatten into messages.</param>
    /// <returns>A read-only list of messages representing the full exception chain.</returns>
    public static IReadOnlyList<IGenericMessage> FlattenException(Exception ex)
    {
        var messages = new List<IGenericMessage>();

        if (ex is AggregateException agg)
        {
            foreach (var inner in agg.Flatten().InnerExceptions)
            {
                messages.Add(GenericMessage.Create(
                    MessageSeverity.Error,
                    inner.Message,
                    inner.GetType().Name,
                    inner.Source ?? LogPlaceholders.NoSource,
                    FlattenedResultCode));
            }
        }
        else
        {
            var current = ex;
            while (current != null)
            {
                messages.Add(GenericMessage.Create(
                    MessageSeverity.Error,
                    current.Message,
                    current.GetType().Name,
                    current.Source ?? LogPlaceholders.NoSource,
                    FlattenedResultCode));
                current = current.InnerException;
            }
        }

        return messages.AsReadOnly();
    }
}
