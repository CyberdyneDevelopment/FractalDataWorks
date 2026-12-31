using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Data;
using Fdw.Results;

namespace Fdw.Operations.Escalation;

/// <summary>Where the alerts of escalation policies are kept (FDW-3863): the rows of ops.EscalationAlert.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IEscalationAlertStore
{
    /// <summary>Adds a new alert.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A failure naming why when the alert could not be kept.</returns>
    Task<Result> Add(EscalationAlertRow alert, CancellationToken cancellationToken = default);

    /// <summary>Writes the changed fields of an alert that is kept, and no other (FDW-8698): the alert was read with the fields a plain read returns.</summary>
    /// <param name="alert">The alert, with its id.</param>
    /// <param name="sets">The fields the change sets.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A failure naming why when the alert could not be written.</returns>
    Task<Result> Update(EscalationAlertRow alert, IReadOnlyList<string> sets, CancellationToken cancellationToken = default);

    /// <summary>Finds an alert by its id.</summary>
    /// <param name="id">The alert's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The alert; none when there is none with that id.</returns>
    Task<Result<EscalationAlertRow?>> Find(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Lists every alert of an evaluation, newest first.</summary>
    /// <param name="tenantId">The evaluation's tenant.</param>
    /// <param name="subjectKind">The owner's kind.</param>
    /// <param name="subjectName">The owner's name.</param>
    /// <param name="evaluationName">The evaluation's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The evaluation's alerts, open and closed.</returns>
    Task<Result<IReadOnlyList<EscalationAlertRow>>> OfEvaluation(
        Guid tenantId, string subjectKind, string subjectName, string evaluationName, CancellationToken cancellationToken = default);

    /// <summary>Lists alerts, newest first.</summary>
    /// <param name="state">One state to list; none lists every alert.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The alerts, whatever their tenant: the caller of the store narrows them.</returns>
    Task<Result<IReadOnlyList<EscalationAlertRow>>> List(string? state, CancellationToken cancellationToken = default);
}
