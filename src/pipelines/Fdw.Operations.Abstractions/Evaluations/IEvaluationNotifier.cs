using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Sends notification rules once, for a Notify policy (FDW-3936, FDW-9493).</summary>
public interface IEvaluationNotifier
{
    /// <summary>Sends each rule, by its Id. A rule that belongs to another tenant than the subject's, and is not one of the platform's, declines.</summary>
    /// <param name="tenantId">The tenant of the subject the evaluation judged.</param>
    /// <param name="rules">The notification rules, by the Id every version of each keeps.</param>
    /// <param name="subject">The one-line subject.</param>
    /// <param name="message">The body.</param>
    /// <param name="metadata">What the channel carries with the notification.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success when every rule sent or declined; the first failure otherwise.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Notify(
        Guid tenantId, IReadOnlyList<Guid> rules, string subject, string message, IReadOnlyDictionary<string, object?> metadata, CancellationToken cancellationToken = default);
}
