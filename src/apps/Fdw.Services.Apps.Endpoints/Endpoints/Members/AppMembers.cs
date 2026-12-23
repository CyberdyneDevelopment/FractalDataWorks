using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Services.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Finds the thing a route over its apps is about (FDW-10001).</summary>
internal static class AppMembers
{
    /// <summary>Reads a thing by its name as the caller, so a thing the caller cannot see is not found.</summary>
    /// <typeparam name="TConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="members">Reads the thing.</param>
    /// <param name="kind">What the thing is, as its app links state it.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The thing, as its app links are asked for it; a failure when it is not there or could not be read.</returns>
    internal static async Task<IGenericResult<AppLinkRequest>> Find<TConfiguration>(
        IDomainConfigurationProvider<TConfiguration> members, string kind, string name, ILogger logger, CancellationToken cancellationToken = default)
        where TConfiguration : IImplementationConfiguration
    {
        var read = (await members.Get(name, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => GenericResult<TConfiguration>.Failure(AppEndpointLog.MemberNotFound(logger, kind, name)));
        return read.IsFailure || read.Value is not { } member
            ? read.ToNewResult<AppLinkRequest>()
            : GenericResult<AppLinkRequest>.Success(new AppLinkRequest(kind, member.Id, member.Name));
    }
}
