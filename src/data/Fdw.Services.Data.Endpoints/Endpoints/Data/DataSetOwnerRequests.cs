using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.DataOwners;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The owner a create or an update of a data set states (FDW-8785): judged by <see cref="IDataSetOwnerChecks"/> before anything is written, so one piece
/// serves the four routes and a request that states no owner never reaches it.
/// </summary>
/// <remarks>
/// The service is reached through the request's services, as the owner list reaches its own, so no constructor of an endpoint base changes and a host-derived
/// endpoint needs nothing new.
/// </remarks>
internal static class DataSetOwnerRequests
{
    /// <summary>Judges the owner a create states.</summary>
    /// <param name="stated">The owner the request states, or null when it states none.</param>
    /// <param name="dataSetName">The new data set's name.</param>
    /// <param name="callerUserId">The calling user, who owns the data set when the request states no owner (FDW-4346).</param>
    /// <param name="http">The request, whose services hold the check.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The owner to write: the stated one when it passes, the caller when none is stated; otherwise why the stated one is refused.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<DataSetOwner>> OfCreate(
        DataSetOwnerPayload? stated, string dataSetName, Guid callerUserId, HttpContext http, CancellationToken cancellationToken)
    {
        if (stated is null)
            return Result<DataSetOwner>.Succeeded(DataSetOwner.OfUser(callerUserId));

        var owner = new DataSetOwner(stated.Kind, stated.Id);
        var checks = http.RequestServices.GetRequiredService<IDataSetOwnerChecks>();
        var judged = await checks.Check(dataSetName, owner, null, cancellationToken).ConfigureAwait(false);
        return judged.IsSuccess ? Result<DataSetOwner>.Succeeded(owner) : judged.PassUp<DataSetOwner>();
    }

    /// <summary>Judges the owner an update states and, when it passes, writes it onto the data set the update is merging into.</summary>
    /// <param name="stated">The owner the request states, or null when it states none, which keeps the stored one.</param>
    /// <param name="stored">The data set as stored, before the update's other changes are merged into it.</param>
    /// <param name="http">The request, whose services hold the check.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the owner is kept or changed; otherwise why the stated one is refused.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> ApplyToUpdate(
        DataSetOwnerPayload? stated, IDataSetImplementationConfiguration stored, HttpContext http, ILogger logger, CancellationToken cancellationToken)
    {
        if (stated is null)
            return Result.Succeeded();

        if (stored is not IOwnedDataSetConfiguration owned)
        {
            return Failure.From(
                DataSetsResultCodes.ByName("OwnerNotAccepted"), logger,
                ResultDetails.Create("name", stored.Name, "implementation", stored.Implementation));
        }

        var owner = new DataSetOwner(stated.Kind, stated.Id);
        var checks = http.RequestServices.GetRequiredService<IDataSetOwnerChecks>();
        var judged = await checks.Check(stored.Name, owner, stored.OwnerOrNone(), cancellationToken).ConfigureAwait(false);
        if (!judged.IsSuccess)
            return judged;

        // Only an update knows the data set's Id, which the right to attach it to a workspace is asked for (FDW-11065).
        var attach = await http.RequestServices.GetRequiredService<DataSetOwnerService>()
            .CheckAttach(stored.Id, stored.Name, owner, stored.OwnerOrNone(), cancellationToken).ConfigureAwait(false);
        if (!attach.IsSuccess)
            return attach;

        DataSetOwners.Set(owned, owner);
        return Result.Succeeded();
    }
}
