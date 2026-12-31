using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// What one kind of transformation does for the <c>/transformations</c> endpoints: build the configuration a create or a change
/// states, and describe a stored one as the payload a read returns.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class TransformationKindBase : TypeOptionBase<TransformationKindBase>, ITransformationKind
{
    /// <summary>Initializes a new instance of the <see cref="TransformationKindBase"/> class.</summary>
    /// <param name="name">The implementation name a request states, such as Field or Built.</param>
    protected TransformationKindBase(string name) : base(name)
    {
    }

    /// <summary>Checks a create request and builds the configuration to store, refusing members that belong to another kind.</summary>
    /// <param name="request">The create request.</param>
    /// <param name="context">The settings and logger.</param>
    /// <param name="cancellationToken">Cancels the reads of the settings the checks need.</param>
    /// <returns>The configuration ready to save, or the refusal.</returns>
    public abstract Task<Result<ITransformationImplementationConfiguration>> Prepare(
        CreateTransformationRequest request, TransformationKindContext context, CancellationToken cancellationToken = default);

    /// <summary>Checks a change and builds the configuration that replaces the stored one, keeping its Id.</summary>
    /// <param name="request">The change; a member it leaves out keeps the stored value.</param>
    /// <param name="existing">The stored transformation, which is of this kind.</param>
    /// <param name="context">The settings and logger.</param>
    /// <param name="cancellationToken">Cancels the reads of the settings the checks need.</param>
    /// <returns>The configuration ready to save, or the refusal.</returns>
    public abstract Task<Result<ITransformationImplementationConfiguration>> PrepareUpdate(
        UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context, CancellationToken cancellationToken = default);

    /// <summary>Adds the members only this kind has to a payload, as a list shows them.</summary>
    /// <param name="transformation">The stored transformation.</param>
    /// <param name="payload">The payload that already carries the members every kind has.</param>
    public abstract void Describe(ITransformationImplementationConfiguration transformation, TransformationPayload payload);

    /// <summary>Adds what the kind can tell about the type of each result to a payload, as a list and a read show it.</summary>
    /// <param name="transformation">The stored transformation.</param>
    /// <param name="payload">The payload <see cref="Describe"/> has filled.</param>
    /// <param name="context">The settings and logger.</param>
    /// <param name="cancellationToken">Cancels the reads of the settings the typing needs.</param>
    /// <returns>Success, with the reason in its messages when the results cannot be typed; or the cancel of a read.</returns>
    /// <remarks>A kind whose transformations produce no typed results leaves the payload as it is.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> AddValueTypes(
        ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Succeeded());

    /// <summary>Adds everything this kind has to a payload, as the read of one transformation shows it.</summary>
    /// <param name="transformation">The stored transformation.</param>
    /// <param name="payload">The payload that already carries the members every kind has.</param>
    /// <param name="context">The settings and logger.</param>
    /// <param name="cancellationToken">Cancels the reads of the settings the typing needs.</param>
    /// <returns>Success, or the refusal when a stored part cannot be read.</returns>
    public virtual async Task<Result> Detail(
        ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)
    {
        Describe(transformation, payload);
        return await AddValueTypes(transformation, payload, context, cancellationToken).ConfigureAwait(false);
    }
}
