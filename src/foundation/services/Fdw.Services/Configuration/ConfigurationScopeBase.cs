using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>A tenant, an organization or another holder of a domain's members, which a provider can be limited to (FDW-10410).</summary>
/// <remarks>A scope only narrows. Row security applies as it does without one, and the caller decides who may read or change a member.</remarks>
public abstract class ConfigurationScopeBase
{
    /// <summary>Initializes the scope.</summary>
    /// <param name="name">The scope as a message shows it.</param>
    /// <param name="platformMembers">Whether reads also answer platform-wide members.</param>
    protected ConfigurationScopeBase(string name, PlatformMembers platformMembers)
    {
        Name = name;
        PlatformMembers = platformMembers;
    }

    /// <summary>Gets the scope as a message shows it.</summary>
    public string Name { get; }

    /// <summary>Gets whether reads also answer platform-wide members. They are never written through the scope.</summary>
    public PlatformMembers PlatformMembers { get; }

    /// <summary>Gets the condition a member of the domain meets when it is in the scope.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="domain">The domain's provider.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The condition, or why the domain or the caller cannot use the scope.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IFilterNode>> Members<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, CancellationToken cancellationToken = default)
        where TImplementationConfiguration : IImplementationConfiguration;

    /// <summary>Gives a member that is about to be made to the scope.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="domain">The domain's provider.</param>
    /// <param name="record">The member.</param>
    /// <returns>Success, or the refusal of a member that states another owner.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Result Own<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, TImplementationConfiguration record)
        where TImplementationConfiguration : IImplementationConfiguration
        => Result.Succeeded();

    /// <summary>States the place of a member that a write may make, until the statement is disposed.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="domain">The domain's provider.</param>
    /// <param name="record">The member.</param>
    /// <returns>The open statement, or <see langword="null"/> when the scope states no place.</returns>
    public virtual IDisposable? State<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, TImplementationConfiguration record)
        where TImplementationConfiguration : IImplementationConfiguration
        => null;

    /// <summary>Puts a member that was just made in the scope, in the unit that made it.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="domain">The domain's provider.</param>
    /// <param name="record">The member.</param>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure that stops the member being made.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> Put<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, TImplementationConfiguration record, ConfigurationWriteScope unit,
        CancellationToken cancellationToken = default)
        where TImplementationConfiguration : IImplementationConfiguration
        => Task.FromResult(Result.Succeeded());
}
