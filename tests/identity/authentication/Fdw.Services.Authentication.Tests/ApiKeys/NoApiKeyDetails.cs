using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Moq;

namespace Fdw.Services.Authentication.Tests.ApiKeys;

/// <summary>
/// The store of API keys' authorization details for tests whose keys were given none (FDW-9649): a kind reads a valid key's details when it
/// validates it, and every key here reads none, as a key made before FDW-9649.
/// </summary>
internal static class NoApiKeyDetails
{
    /// <summary>A store that answers no details for every key.</summary>
    /// <returns>The store.</returns>
    public static IApiKeyAuthorizationDetailStore Store()
    {
        var store = new Mock<IApiKeyAuthorizationDetailStore>();
        store.Setup(s => s.Read(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<AuthorizationDetail>>.Success([]));
        return store.Object;
    }
}
