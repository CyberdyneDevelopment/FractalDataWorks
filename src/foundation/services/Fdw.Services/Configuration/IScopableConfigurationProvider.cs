using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>Gives a domain's provider limited to one scope (FDW-10410).</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IScopableConfigurationProvider<TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the provider limited to a scope. It is for the caller that asked and is not kept past the request.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The limited provider, or why the domain or the caller cannot use the scope.</returns>
    Task<Result<IScopedConfigurationProvider<TImplementationConfiguration>>> Within(ConfigurationScopeBase scope, CancellationToken cancellationToken = default);
}
