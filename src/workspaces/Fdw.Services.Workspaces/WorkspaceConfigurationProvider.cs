using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the Workspace configuration.</summary>
/// <remarks>
/// A workspace's <c>Description</c> is not a column of <c>workspace.WorkspaceConfiguration</c> (FDW-6208): it is a row of the descriptions table under the
/// description type <c>Workspace</c>, written in the unit of the workspace's save, read with every workspace this provider composes with its filled members, and removed with the
/// workspace. A list search finds a workspace by its name and its description (FDW-8146). A workspace of a type this host does not have is left out of a list and reported in
/// the answer, so one type a host lacks does not stop every other workspace being listed; a read or a change of that one workspace is still refused.
/// </remarks>
public sealed class WorkspaceConfigurationProvider
    : DomainConfigurationProviderBase<IWorkspaceImplementationConfiguration, WorkspaceDomainConfiguration>,
      IWorkspaceConfigurationProvider,
      IConfigurationWriteObserver<IWorkspaceImplementationConfiguration>,
      IConfigurationOwnText<IWorkspaceImplementationConfiguration>,
      IReferencedConfigurationProvider<IWorkspaceImplementationConfiguration>
{
    /// <summary>The name the one workspace implementation is registered under, which every workspace's domain row states.</summary>
    public const string ImplementationName = "Workspace";

    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each workspace's description in the unit of the workspace's save (FDW-6208).</param>
    /// <param name="queries">Lets a list search the descriptions of the workspaces and read each one's own with its row (FDW-8146).</param>
    public WorkspaceConfigurationProvider(
        ILogger<WorkspaceConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _queries = queries;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => WorkspaceDescriptionType.OptionName;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>The rows of <see cref="WorkspaceDomainConfiguration"/> as plain records.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<ConfigurationPage<DomainConfiguration>>> IDomainRecordProvider<DomainConfiguration>.Get(DomainQuery query, CancellationToken ct)
        => PlainRecords.Of(await Get(query, ct).ConfigureAwait(false), ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IReadOnlyList<DomainConfiguration>>> IDomainRecordProvider<DomainConfiguration>.Get(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        => PlainRecords.Of(await Get(ids, ct).ConfigureAwait(false));

    /// <inheritdoc />
    public void SetOwnText(IWorkspaceImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> UpdateAlongside(
        IWorkspaceImplementationConfiguration record, string domain, string implementationName, string name,
        Func<ConfigurationWriteScope, CancellationToken, Task<Result>> alongside, CancellationToken cancellationToken = default)
    {
        var begun = await BeginWriteScope(cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var begunValue)) return begun.PassUp();

        await using var unit = begunValue!;
        var written = await Update(record, domain, implementationName, name, unit, cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess) written = await alongside(unit, cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
        {
            await unit.Rollback(cancellationToken).ConfigureAwait(false);
            return written;
        }

        return await unit.Commit(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>A workspace that carries no text removes the description it had; nothing is invented.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IWorkspaceImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A workspace's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);
}
