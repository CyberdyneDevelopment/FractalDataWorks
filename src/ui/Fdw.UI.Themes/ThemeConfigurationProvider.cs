using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Conventions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.UI.Themes.Commands;
using Fdw.UI.Themes.Configuration;
using Fdw.UI.Themes.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.UI.Themes;

/// <summary>Supplies the Theme configuration.</summary>
public sealed class ThemeConfigurationProvider
    : DomainConfigurationProviderBase<IThemeImplementationConfiguration>,
      IThemeConfigurationProvider,
      IConfigurationListSearch,
      IConfigurationWriteObserver<IThemeImplementationConfiguration>,
      IReferencedConfigurationProvider<IThemeImplementationConfiguration>,
      IConfigurationWriteGate<IThemeImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = ThemeDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly ILogger<ThemeConfigurationProvider> _logger;
    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;
    private readonly IAuthenticationContextAccessor? _authentication;

    /// <summary>Initializes a new instance of the <see cref="ThemeConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each theme's description in the unit of the theme's save (FDW-6208).</param>
    /// <param name="queries">Supplies the condition that searches the list of themes by their descriptions (FDW-8147); no read of this provider reads a text.</param>
    /// <param name="authentication">Says who the caller is, so the default theme is written only from the global tenant or a system context for no tenant
    /// (FDW-8232). Without it every write of the default is refused with THEMES-60389.</param>
    public ThemeConfigurationProvider(
        ILogger<ThemeConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionQueries queries,
        IAuthenticationContextAccessor? authentication = null)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _logger = logger ?? NullLogger<ThemeConfigurationProvider>.Instance;
        _writer = writer;
        _queries = queries;
        _authentication = authentication;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    /// <remarks>A theme's own text is not read with its row: it is read where it is read today, and only the search reaches it here.</remarks>
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>
    /// A theme's <c>Description</c> is not a column of <c>settings.ThemeConfiguration</c> (FDW-6208): it is a row of the descriptions table under the description type
    /// <c>Theme</c>. A theme is never filled on load, so a theme loaded and saved again (the default theme moving, an update of the colors) carries a null text and keeps
    /// the stored one; a text the save states is written and a stated blank removes it.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IThemeImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DescribeWhenStated(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A theme's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);

    /// <summary>Reads the theme marked as the default.</summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The default theme; a failure when the read fails, and a not-found failure when no theme is marked.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IThemeImplementationConfiguration>> GetDefault(CancellationToken ct = default)
    {
        var all = await Get(ct).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue)) return all.PassUp<IThemeImplementationConfiguration>();

        return allValue?.FirstOrDefault(theme => theme.IsDefault) is { } found
            ? Result<IThemeImplementationConfiguration>.Succeeded(found)
            : Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.NoDefaultTheme(_logger));
    }

    /// <summary>Makes the named theme the default and the one that was the default an ordinary theme.</summary>
    /// <remarks>
    /// One unit of work holds the two records that change. The old default is cleared first: the store
    /// allows one current default row, so marking the new one while the old still is refuses the write.
    /// </remarks>
    /// <param name="name">The theme to make the default.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success; a not-found failure when no theme carries the name; or the read or write failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> SetDefault(string name, CancellationToken ct = default)
    {
        // Moving the default writes the theme that was the default as well, so who may move it is judged before anything is read or written (FDW-8232).
        var judged = DefaultWriter(name);
        if (!judged.IsSuccess) return judged;

        var target = await Get(name, ct).ConfigureAwait(false);
        if (!target.HasSucceeded(out var targetValue)) return target.PassUp();
        if (targetValue is not { } chosen)
            return Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.ThemeNotFound(_logger, name));

        var all = await Get(ct).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue)) return all.PassUp();

        var previous = allValue?.FirstOrDefault(theme => theme.IsDefault && theme.Id != chosen.Id);
        if (previous is null && chosen.IsDefault)
        {
            ThemeConfigurationProviderLog<ThemeConfigurationProvider>.DefaultThemeUnchanged(_logger, chosen.Name);
            return Result.Succeeded();
        }

        var moved = await SaveDefaultMove(previous, chosen, ct).ConfigureAwait(false);
        if (!moved.IsSuccess) return moved;

        if (previous is null)
            ThemeConfigurationProviderLog<ThemeConfigurationProvider>.DefaultThemeSet(_logger, chosen.Name);
        else
            ThemeConfigurationProviderLog<ThemeConfigurationProvider>.DefaultThemeMoved(_logger, chosen.Name, previous.Name);
        return moved;
    }

    /// <summary>Removes the named theme unless it is the default or a built-in theme.</summary>
    /// <param name="name">The theme to remove.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success; a not-found failure; a conflict failure naming why the theme stays; or the read or delete failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(string name, CancellationToken ct = default)
    {
        var found = await Get(name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp();
        if (foundValue is not { } theme)
            return Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.ThemeNotFound(_logger, name));
        if (theme.IsDefault)
            return Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.CannotRemoveDefaultTheme(_logger, theme.Name));
        if (theme.IsBuiltIn)
            return Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.CannotRemoveBuiltInTheme(_logger, theme.Name));

        return await Delete(theme.Name, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveDefaultMove(
        IThemeImplementationConfiguration? previous, IThemeImplementationConfiguration chosen, CancellationToken ct)
    {
        var scope = await BeginWriteScope(ct).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue) || scopeValue is not { } opened) return scope.PassUp();

        await using var unit = opened;

        if (previous is not null)
        {
            previous.IsDefault = false;
            var cleared = await Update(previous, previous.Domain, previous.Implementation, previous.Name, unit, ct).ConfigureAwait(false);
            if (cleared.IsFailure)
            {
                await unit.Rollback(ct).ConfigureAwait(false);
                return cleared;
            }
        }

        chosen.IsDefault = true;
        var marked = await Update(chosen, chosen.Domain, chosen.Implementation, chosen.Name, unit, ct).ConfigureAwait(false);
        if (marked.IsFailure)
        {
            await unit.Rollback(ct).ConfigureAwait(false);
            return marked;
        }

        return await unit.Commit(ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The default theme is one for the whole server (FDW-8232): a write that sets or keeps a theme's IsDefault is admitted only for a caller acting in
    /// the global tenant, or a system context working for no tenant. Any other theme write follows the tenant's own rules, unchanged.
    /// </remarks>
    [ReturnsResultCodes(60389, 102951)]
    public Result Admits(IThemeImplementationConfiguration record) => record.IsDefault ? DefaultWriter(record.Name) : Result.Succeeded();

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Result AdmitsRemoval(Guid id, string name) => Result.Succeeded();

    [ReturnsResultCodes(60389, 102951)]
    private Result DefaultWriter(string themeName)
    {
        if (_authentication is null)
        {
            return Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.DefaultThemeWriterUnknown(_logger, themeName));
        }

        var caller = _authentication.Current;
        return ServerWriters.May(caller)
            ? Result.Succeeded()
            : Failure.From(ThemeConfigurationProviderLog<ThemeConfigurationProvider>.DefaultThemeWriteNotGlobal(
                _logger, themeName, caller?.ActiveTenantId?.ToString() ?? LogPlaceholders.None));
    }
}
