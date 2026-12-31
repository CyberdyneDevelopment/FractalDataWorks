using Fdw.Collections;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Fdw.Services.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services;

namespace Fdw.Services.Identity.JwtAssertion;

/// <summary>
/// Builds the JwtAssertionIdentity implementation.
/// </summary>
/// <remarks>
/// Nothing to resolve here, so it completes synchronously. The provider contract is asynchronous
/// because RESOLVING may be; an implementation with nothing to fetch has nothing to await.
/// </remarks>
public sealed class JwtAssertionIdentityProvider
    : ImplementationServiceProviderBase<IIdentityService, IIdentityServiceImplementationConfiguration>,
      IJwtAssertionIdentityProvider
{
    private readonly IJwtAssertionIdentityFactory _factory;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtAssertionIdentityProvider"/> class.
    /// </summary>
    /// <param name="factory">Builds the service.</param>
    /// <param name="logger">The logger the refusals of this provider are written to.</param>
    public JwtAssertionIdentityProvider(IJwtAssertionIdentityFactory factory, ILogger<JwtAssertionIdentityProvider>? logger = null)
        : base(logger)
    {
        _factory = factory;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<IIdentityService>> Create(
        IIdentityServiceImplementationConfiguration configuration,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_factory.Create(configuration));
}
