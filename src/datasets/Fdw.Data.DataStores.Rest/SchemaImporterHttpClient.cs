using System;
using System.Net.Http;
using Fdw.Data.DataStores.Rest.Results;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataStores.Rest;

/// <summary>
/// The one place a schema importer builds the client it fetches an address with.
/// </summary>
/// <remarks>
/// The client is built on <see cref="OutboundAddressHandlers"/>: the request, a redirect and the connection are each asked of the outbound address
/// policy, so an address the platform administrator does not allow is refused before a connection is opened.
/// </remarks>
internal static class SchemaImporterHttpClient
{
    /// <summary>Builds the client a schema importer fetches <paramref name="source"/> with.</summary>
    /// <param name="policy">The outbound address policy the importer was built with.</param>
    /// <param name="timeout">How long a request may take.</param>
    /// <param name="source">The address the caller stated; named in the failure of an importer built without a policy.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <returns>The client, or the <c>OutboundPolicyRequired</c> failure when the importer has no policy.</returns>
    public static IGenericResult<HttpClient> Create(IOutboundAddressPolicy? policy, TimeSpan timeout, string source, ILogger logger)
    {
        if (policy is null)
        {
            return GenericResult<HttpClient>.Failure(
                RestDataStoreResultCodes.ByName("OutboundPolicyRequired"), logger,
                ResultDetails.Create().With("Source", source));
        }

        return GenericResult<HttpClient>.Success(new HttpClient(OutboundAddressHandlers.Create(policy), disposeHandler: true) { Timeout = timeout });
    }
}
