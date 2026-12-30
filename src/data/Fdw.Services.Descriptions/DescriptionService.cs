using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Descriptions.Configuration;
using Fdw.Services.Descriptions.Logging;
using Fdw.Services.Descriptions.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Descriptions;

/// <summary>
/// The descriptions service. A description is one or more parts: each a domain row (<c>catalog.Description</c>) and its text (<c>catalog.DescriptionConfiguration</c>),
/// written together through the description provider, so version-on-write and cache invalidation are the provider's. A text within the part length is one part; a longer
/// one is split (<see cref="DescriptionParts"/>) and every read joins the parts back, so no caller sees one. Nothing here is defaulted: a missing type, sub-type, thing,
/// language or text is a failed result that names it, and a read of a language that has no row is not found.
/// </summary>
public sealed partial class DescriptionService : IDescriptionService, IDescriptionWriter, IDescriptionReader
{
    // The members of one thing are a handful (a sub-type in a language each, and each in a few parts), so a read of them takes the whole page rather than a limit
    // that would cut a thing's descriptions short; the same marker TagSelection uses for every row.
    private const int EveryRow = int.MaxValue - 1;

    private const string DomainName = "Description";
    private const string CatalogPath = "catalog";

    private readonly IDescriptionConfigurationProvider _descriptions;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly int _partLength;
    private readonly ITypeOption _declaring;
    private readonly ISystemRoleConfiguration? _systemRoles;
    private readonly ILogger<DescriptionService> _logger;

    /// <summary>Initializes a new instance of the <see cref="DescriptionService"/> class.</summary>
    /// <param name="descriptions">Reads and writes the descriptions.</param>
    /// <param name="settings">Where the language of today's descriptions is read.</param>
    /// <param name="gateways">The configuration gateway, whose key chunk size says how many keys one read names.</param>
    /// <param name="authentication">The calling principal, whose tenant's own language applies when it has one. A singleton accessor, so the service is one too and a provider that holds it is not captive.</param>
    /// <param name="partLength">The most characters one row holds: <see cref="DescriptionServiceTypes.PartLength"/>, which registration refuses below 1. A longer text is saved as parts.</param>
    /// <param name="declaring">The service type that declares the length limit a server that states no <c>DescriptionMaximumLength</c> has.</param>
    /// <param name="systemRoles">
    /// Says which role is the administrator's, for a platform administrator's write of a system-owned description (FDW-8411). Null on a host that registers no
    /// administrator role (no authorization service type): then such a write, with its setting on, is refused, and nothing else depends on it.
    /// </param>
    /// <param name="logger">The logger.</param>
    public DescriptionService(
        IDescriptionConfigurationProvider descriptions,
        IEffectiveSettingsProvider settings,
        IConfigurationGatewayProvider gateways,
        IAuthenticationContextAccessor authentication,
        int partLength,
        ITypeOption declaring,
        ISystemRoleConfiguration? systemRoles,
        ILogger<DescriptionService>? logger = null)
    {
        if (partLength < 1)
            throw new ArgumentOutOfRangeException(nameof(partLength), partLength, "A part holds at least one character");

        _descriptions = descriptions;
        _settings = settings;
        _gateways = gateways;
        _authentication = authentication;
        _partLength = partLength;
        _declaring = declaring;
        _systemRoles = systemRoles;
        _logger = logger ?? NullLogger<DescriptionService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Language(CancellationToken cancellationToken = default)
    {
        var read = await _settings.Read<string>(SettingDefinitions.DescriptionLanguage, _authentication.Current?.ActiveTenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
        {
            return read.PassUp<string>();
        }

        return found.TryGetValue(out var language) && !string.IsNullOrWhiteSpace(language)
            ? Result<string>.Succeeded(language)
            : Failure.From(DescriptionsResultCodes.ByName("DescriptionLanguageNotStated"), _logger, ResultDetails.Create("setting", SettingDefinitions.DescriptionLanguage));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Save(
        DescriptionKey key, string thingName, DescriptionOwner? owner, string text, CancellationToken cancellationToken = default)
    {
        var prepared = await Prepare(key, thingName, owner, text, cancellationToken).ConfigureAwait(false);
        if (!prepared.HasSucceeded(out var preparedValue) || preparedValue is not { } parts) return prepared.PassUp();

        // All the parts land together or none do: a text of three parts is never half written.
        return await _descriptions.InUnit(unit => SaveParts(key, parts, unit, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Save(
        DescriptionKey key, string thingName, DescriptionOwner? owner, string text, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var prepared = await Prepare(key, thingName, owner, text, cancellationToken).ConfigureAwait(false);
        if (!prepared.HasSucceeded(out var preparedValue) || preparedValue is not { } parts) return prepared.PassUp();

        return await SaveParts(key, parts, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(DescriptionKey key, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var valid = Check(key);
        if (!valid.IsSuccess) return valid;

        return (await RemoveRows(PartsOf(key), keepThingIds: [], unit, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Describe(
        string type, string subType, Guid thingId, string thingName, string? text, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var language = await Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag) return language.PassUp();

        var key = new DescriptionKey(type, subType, thingId, tag);
        Func<ConfigurationWriteScope, Task<Result>> write = string.IsNullOrWhiteSpace(text)
            ? moved => Delete(key, moved, cancellationToken)
            : moved => Save(key, thingName, null, text!, moved, cancellationToken);
        var deferred = await WrittenAfterOwner(type, thingId, unit, write, cancellationToken).ConfigureAwait(false);
        if (!deferred.HasSucceeded(out var deferredValue))
            return deferred.PassUp();

        if (deferredValue)
            return Result.Succeeded();

        return string.IsNullOrWhiteSpace(text)
            ? await Delete(key, unit, cancellationToken).ConfigureAwait(false)
            : await Save(key, thingName, null, text, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DeleteAbout(string type, Guid thingId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var valid = CheckThing(type, thingId);
        if (!valid.IsSuccess) return valid;

        var deferred = await WrittenAfterOwner(type, thingId, unit, moved => DeleteAbout(type, thingId, moved, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (!deferred.HasSucceeded(out var deferredValue))
            return deferred.PassUp();

        if (deferredValue)
            return Result.Succeeded();

        return (await RemoveRows(
            [Equal("DescriptionType", type), Equal("ThingId", thingId)], keepThingIds: [], unit, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DeleteOwnedBy(string type, Guid ownerId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var valid = CheckThing(type, ownerId);
        if (!valid.IsSuccess) return valid;

        return (await RemoveRows(
            [Equal("DescriptionType", type), Equal("OwnerId", ownerId)], keepThingIds: [], unit, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DeleteOwnedExcept(
        string type, string subType, string language, Guid ownerId, IReadOnlyCollection<Guid> keepThingIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var valid = Check(new DescriptionKey(type, subType, ownerId, language));
        if (!valid.IsSuccess) return valid;

        return (await RemoveRows(
            [Equal("DescriptionType", type), Equal("DescriptionSubType", subType), Equal("Language", language), Equal("OwnerId", ownerId)],
            keepThingIds, unit, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DescribeOwned(
        string type, string subType, DescriptionOwner owner, IReadOnlyList<OwnedDescription> things, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var language = await Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag) return language.PassUp();

        var valid = Check(new DescriptionKey(type, subType, owner.Id, tag));
        if (!valid.IsSuccess) return valid;

        // One read of every part of every description the owner holds of this type, on the unit; what is written and what is removed is decided from it.
        var read = await _descriptions.ReadCurrent(
            Current([
                Equal(nameof(DescriptionDomainConfiguration.DescriptionType), type),
                Equal(nameof(DescriptionDomainConfiguration.DescriptionSubType), subType),
                Equal(nameof(DescriptionDomainConfiguration.Language), tag),
                Equal(nameof(DescriptionDomainConfiguration.OwnerId), owner.Id),
            ]),
            unit,
            cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows) return read.PassUp();

        var kept = new HashSet<Guid>();
        var written = await WriteOwned(new DescriptionKey(type, subType, owner.Id, tag), owner, things, rows, kept, unit, cancellationToken).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue)) return written.PassUp();

        var removed = await RemoveNotKept(rows, kept, unit, cancellationToken).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedValue)) return removed.PassUp();

        DescriptionsLog<DescriptionService>.DescribedOwned(_logger, type, owner.Id, things.Count, writtenValue.Written, writtenValue.Removed + removedValue);
        return Result.Succeeded();
    }

    // Writes each held thing whose text, name or owner name changed, from the rows already read, and records in kept every thing that still has a text. The key
    // (the owner's) names the type, subtype and language; each thing is written under its own Id. Answers how many things it wrote and how many surplus parts it removed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(int Written, int Removed)>> WriteOwned(
        DescriptionKey owned, DescriptionOwner owner, IReadOnlyList<OwnedDescription> things, IReadOnlyList<DescriptionDomainConfiguration> rows, HashSet<Guid> kept,
        ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var held = rows.GroupBy(row => row.ThingId).ToDictionary(group => group.Key, group => group.ToList());
        var written = 0;
        var removed = 0;
        foreach (var thing in things)
        {
            if (string.IsNullOrWhiteSpace(thing.Text) || !kept.Add(thing.ThingId)) continue;

            List<DescriptionDomainConfiguration> parts = held.TryGetValue(thing.ThingId, out var found) ? found : [];
            if (parts.Count > 0 && Unchanged(parts, thing, owner)) continue;

            var prepared = await Prepare(new DescriptionKey(owned.Type, owned.SubType, thing.ThingId, owned.Language), thing.ThingName, owner, thing.Text, cancellationToken).ConfigureAwait(false);
            if (!prepared.HasSucceeded(out var preparedValue) || preparedValue is not { } toSave) return prepared.PassUp<(int, int)>();

            var saved = await SaveOwnedParts(toSave, parts, unit, cancellationToken).ConfigureAwait(false);
            if (!saved.HasSucceeded(out var savedValue)) return saved.PassUp<(int, int)>();

            written++;
            removed += savedValue;
        }

        return Result<(int Written, int Removed)>.Succeeded((written, removed));
    }

    // Removes every row read for a thing the owner no longer holds or no longer describes. Answers how many it removed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> RemoveNotKept(
        IReadOnlyList<DescriptionDomainConfiguration> rows, HashSet<Guid> kept, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var row in rows.Where(row => !kept.Contains(row.ThingId)))
        {
            var deleted = await _descriptions.Delete(row.Id, unit, cancellationToken).ConfigureAwait(false);
            if (!deleted.IsSuccess) return deleted.PassUp<int>();

            removed++;
            DescriptionsLog<DescriptionService>.Deleted(_logger, row.Name);
        }

        return Result<int>.Succeeded(removed);
    }

    // A thing whose stored parts already say its text, under its name and its owner's name, is left as it is: nothing is written for it.
    private static bool Unchanged(List<DescriptionDomainConfiguration> parts, OwnedDescription thing, DescriptionOwner owner)
        => DescriptionParts.AreContiguous(parts.Select(part => part.Ordinal))
           && string.Equals(DescriptionParts.Join(parts.Select(part => (part.Ordinal, part.Text))), thing.Text, StringComparison.Ordinal)
           && string.Equals(parts[0].ThingName, thing.ThingName, StringComparison.Ordinal)
           && string.Equals(parts[0].OwnerName, owner.Name, StringComparison.Ordinal);

    // Writes the parts of one owned description and removes the parts it held above them, from the parts already read: no second read for each thing. Answers how
    // many parts it removed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> SaveOwnedParts(
        IReadOnlyList<IDescriptionImplementationConfiguration> parts, List<DescriptionDomainConfiguration> held, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        foreach (var part in parts)
        {
            var saved = await _descriptions.Save<IDescriptionImplementationConfiguration>(part, DomainName, DomainName, part.Name, unit, cancellationToken).ConfigureAwait(false);
            if (!saved.IsSuccess) return saved.PassUp<int>();
        }

        var removed = 0;
        foreach (var stale in held.Where(row => row.Ordinal > parts.Count))
        {
            var deleted = await _descriptions.Delete(stale.Id, unit, cancellationToken).ConfigureAwait(false);
            if (!deleted.IsSuccess) return deleted.PassUp<int>();

            removed++;
        }

        DescriptionsLog<DescriptionService>.Saved(_logger, parts[0].Name);
        return Result<int>.Succeeded(removed);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(DescriptionKey key, CancellationToken cancellationToken = default)
    {
        var valid = Check(key);
        if (!valid.IsSuccess) return valid;

        var deleted = await _descriptions.InUnit(unit => DeleteWhole(key, unit, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (deleted.IsSuccess) DescriptionsLog<DescriptionService>.Deleted(_logger, key.AsName());
        return deleted;
    }

    // The public delete names a description that must be there: one that holds no part is refused with the provider's own coded message, as on the 1.5 line, where the delete of a
    // row that is not there fails. Only a delete a caller asks for is refused so; the removal inside a save (the parts above the last it wrote) and the unit overload of Delete
    // (Describe with no text) have nothing to remove in their normal case and pass.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DeleteWhole(DescriptionKey key, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var removed = await RemoveRows(PartsOf(key), keepThingIds: [], unit, cancellationToken).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedValue)) return removed.PassUp();

        return removedValue == 0
            ? Failure.From(DefaultConfigurationProviderLog<DescriptionService>.DeleteTargetNotFound(_logger, nameof(IDescriptionImplementationConfiguration), key.AsName()))
            : Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyDictionary<Guid, DescriptionEntry>>> ReadMany(
        string type, string subType, IReadOnlyCollection<Guid> thingIds, CancellationToken cancellationToken = default)
        => ReadSet(type, subType, thingIds, nameof(DescriptionDomainConfiguration.ThingId), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Fill<T>(
        string type, string subType, IReadOnlyList<T> things, Func<T, Guid> idOf, Action<T, string> fill, CancellationToken cancellationToken = default)
    {
        var read = await ReadMany(type, subType, [.. things.Select(idOf)], cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } texts) return read.PassUp();

        foreach (var thing in things)
        {
            if (texts.TryGetValue(idOf(thing), out var entry)) fill(thing, entry.Text);
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyDictionary<Guid, DescriptionEntry>>> ReadOwnedBy(
        string type, string subType, IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default)
        => ReadSet(type, subType, ownerIds, nameof(DescriptionDomainConfiguration.OwnerId), cancellationToken);

    // The descriptions of a set, in the language of today: one query for each chunk of keys, answered from the domain rows alone, because the text is a column
    // of the domain row (FDW-6123). A query returns EVERY part of EVERY description asked for, and the parts are joined here, so a page of 580 data sets is still one
    // query (the chunks of the gateway's key chunk size are the only reason there is ever more than one), never one for a description or for a part.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, DescriptionEntry>>> ReadSet(
        string type, string subType, IReadOnlyCollection<Guid> keys, string keyColumn, CancellationToken cancellationToken)
    {
        var typeFound = CheckType(type);
        if (!typeFound.IsSuccess) return typeFound.PassUp<IReadOnlyDictionary<Guid, DescriptionEntry>>();

        if (string.IsNullOrWhiteSpace(subType) || ReferenceEquals(DescriptionSubTypes.ByName(subType), DescriptionSubTypes.NotFound))
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionSubTypeUnknown"), _logger, ResultDetails.Create("subType", subType));

        var language = await Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue)) return language.PassUp<IReadOnlyDictionary<Guid, DescriptionEntry>>();

        var found = new Dictionary<Guid, DescriptionEntry>();
        if (keys.Count == 0) return Result<IReadOnlyDictionary<Guid, DescriptionEntry>>.Succeeded(found);

        DescriptionsLog<DescriptionService>.ReadingMany(_logger, type, keys.Count);
        foreach (var chunk in keys.Distinct().Chunk(_gateways.KeyChunkSize))
        {
            var rows = await RowsOf(new DomainQuery(ManyOf(type, subType, languageValue!, keyColumn, chunk), null, 0, EveryRow, false, null), cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } read) return rows.PassUp<IReadOnlyDictionary<Guid, DescriptionEntry>>();

            foreach (var description in read.GroupBy(row => row.ThingId))
            {
                var entry = EntryOf([.. description]);
                if (!entry.HasSucceeded(out var entryValue) || entryValue is null) return entry.PassUp<IReadOnlyDictionary<Guid, DescriptionEntry>>();

                found[description.Key] = entryValue;
            }
        }

        return Result<IReadOnlyDictionary<Guid, DescriptionEntry>>.Succeeded(found);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyCollection<Guid>>> Find(string type, string subType, string text, CancellationToken cancellationToken = default)
    {
        var typeFound = CheckType(type);
        if (!typeFound.IsSuccess) return typeFound.PassUp<IReadOnlyCollection<Guid>>();

        if (string.IsNullOrWhiteSpace(subType) || ReferenceEquals(DescriptionSubTypes.ByName(subType), DescriptionSubTypes.NotFound))
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionSubTypeUnknown"), _logger, ResultDetails.Create("subType", subType));

        var language = await Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue)) return language.PassUp<IReadOnlyCollection<Guid>>();

        if (string.IsNullOrWhiteSpace(text)) return Result<IReadOnlyCollection<Guid>>.Succeeded(new List<Guid>());

        // Any part may hold the text, so a thing is named once whatever number of its parts do. A phrase that crosses the end of one part and the start of the next is in no part: it is not found.
        var rows = await RowsOf(new DomainQuery(Containing(type, subType, languageValue!, text), null, 0, EveryRow, false, null), cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } read) return rows.PassUp<IReadOnlyCollection<Guid>>();

        return Result<IReadOnlyCollection<Guid>>.Succeeded([.. read.Select(row => row.ThingId).Distinct()]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<DescriptionVersion>>> Versions(string type, string subType, Guid thingId, CancellationToken cancellationToken = default)
    {
        var typeFound = CheckType(type);
        if (!typeFound.IsSuccess) return typeFound.PassUp<IReadOnlyList<DescriptionVersion>>();

        if (string.IsNullOrWhiteSpace(subType) || ReferenceEquals(DescriptionSubTypes.ByName(subType), DescriptionSubTypes.NotFound))
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionSubTypeUnknown"), _logger, ResultDetails.Create("subType", subType));

        var language = await Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue)) return language.PassUp<IReadOnlyList<DescriptionVersion>>();

        // Every version of every part of the description, retired and deleted ones too: the one read that does not filter to the current rows.
        var rows = await new ConfigurationRowReader(_gateways, DescriptionServiceTypes.ConfigurationConnection, CatalogPath, DomainName, _logger.ForOwner<ConfigurationRowReader>())
            .Page(Of(type, subType, thingId, languageValue!), ["RowId"], 0, EveryRow, false, cancellationToken)
            .ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<IReadOnlyList<DescriptionVersion>>();

        try
        {
            return Result<IReadOnlyList<DescriptionVersion>>.Succeeded(DescriptionParts.Versions(rowsValue!
                .Select(row => (
                    Ordinal: (int)(row.Number(nameof(DescriptionDomainConfiguration.Ordinal)) ?? throw new InvalidOperationException($"A version of {DomainName} has no value in its column 'Ordinal'")),
                    Text: row.Text("Text") ?? string.Empty,
                    At: row.Moment("ModifyDate") ?? throw new InvalidOperationException($"A version of {DomainName} has no value in its column 'ModifyDate'"),
                    Deleted: row.Flag("IsDeleted") ?? throw new InvalidOperationException($"A version of {DomainName} has no value in its column 'IsDeleted'")))
                .ToList()));
        }
        catch (InvalidOperationException exception)
        {
            return Failure.From(Fdw.Services.Configuration.Logging.ConfigurationRowReaderLog<DescriptionService>.ColumnMissing(_logger, DomainName, exception.Message));
        }
    }

    // Writes the parts, then removes the parts the description had above them: fewer parts than before leaves no stale higher Ordinal behind.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveParts(
        DescriptionKey key, IReadOnlyList<IDescriptionImplementationConfiguration> parts, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        foreach (var part in parts)
        {
            var saved = await _descriptions.Save<IDescriptionImplementationConfiguration>(part, DomainName, DomainName, part.Name, unit, cancellationToken).ConfigureAwait(false);
            if (!saved.IsSuccess) return saved;
        }

        var removed = await RemoveRows([.. PartsOf(key), Above("Ordinal", parts.Count)], keepThingIds: [], unit, cancellationToken).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedValue)) return removed.PassUp();

        DescriptionsLog<DescriptionService>.SavedAsParts(_logger, key.AsName(), parts.Count, removedValue);
        DescriptionsLog<DescriptionService>.Saved(_logger, key.AsName());
        return Result.Succeeded();
    }

    // The rows of a query, whole, or the failure that stopped the read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<DescriptionDomainConfiguration>>> RowsOf(DomainQuery query, CancellationToken cancellationToken)
    {
        var page = await _descriptions.Get(query, cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is null) return page.PassUp<List<DescriptionDomainConfiguration>>();

        var rows = new List<DescriptionDomainConfiguration>();
        await foreach (var row in pageValue.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<List<DescriptionDomainConfiguration>>()
            : Result<List<DescriptionDomainConfiguration>>.Succeeded(rows);
    }

    // The parts of ONE description, joined in Ordinal order into the text that was written; the parts must be 1 to n with no gap, or the text is not the one written.
    [ReturnsResultCodes(91400)]
    private Result<DescriptionEntry> EntryOf(IReadOnlyList<DescriptionDomainConfiguration> parts)
    {
        var first = parts.OrderBy(part => part.Ordinal).First();
        if (!DescriptionParts.AreContiguous(parts.Select(part => part.Ordinal)))
        {
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionPartsBroken"), _logger, ResultDetails.Create("type", first.DescriptionType, "thingId", first.ThingId.ToString("D"), "language", first.Language)
                    .With("ordinals", string.Join(",", parts.Select(part => part.Ordinal).OrderBy(ordinal => ordinal))));
        }

        return Result<DescriptionEntry>.Succeeded(new DescriptionEntry(
            new DescriptionKey(first.DescriptionType, first.DescriptionSubType, first.ThingId, first.Language),
            first.ThingName,
            OwnerOf(first.OwnerId, first.OwnerName),
            DescriptionParts.Join(parts.Select(part => (part.Ordinal, part.Text)))));
    }

    private static FilterExpression Containing(string type, string subType, string language, string text)
        => new()
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    Equal(nameof(DescriptionDomainConfiguration.DescriptionType), type),
                    Equal(nameof(DescriptionDomainConfiguration.DescriptionSubType), subType),
                    Equal(nameof(DescriptionDomainConfiguration.Language), language),
                    new FilterCondition { PropertyName = nameof(DescriptionDomainConfiguration.Text), Operator = FilterOperators.ByName("Contains"), Value = text },
                ]
            }
        };

    private static FilterExpression ManyOf(string type, string subType, string language, string keyColumn, Guid[] keys)
        => new()
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    Equal(nameof(DescriptionDomainConfiguration.DescriptionType), type),
                    Equal(nameof(DescriptionDomainConfiguration.DescriptionSubType), subType),
                    Equal(nameof(DescriptionDomainConfiguration.Language), language),
                    new FilterCondition { PropertyName = keyColumn, Operator = FilterOperators.ByName("In"), Value = keys.Cast<object?>().ToList() },
                ]
            }
        };

    // The text, the names and the key written as the implementation records the provider saves (one for each part), or the refusal that stops it before anything is written.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IDescriptionImplementationConfiguration>>> Prepare(
        DescriptionKey key, string thingName, DescriptionOwner? owner, string text, CancellationToken cancellationToken)
    {
        var valid = Check(key);
        if (!valid.IsSuccess) return valid.PassUp<IReadOnlyList<IDescriptionImplementationConfiguration>>();

        var named = CheckNames(key, thingName, owner);
        if (!named.IsSuccess) return named.PassUp<IReadOnlyList<IDescriptionImplementationConfiguration>>();

        if (string.IsNullOrWhiteSpace(text))
        {
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionTextMissing"), _logger, ResultDetails.Create("type", key.Type, "thingId", key.ThingId.ToString("D"), "language", key.Language));
        }

        var within = await WithinMaximumLength(key, text, cancellationToken).ConfigureAwait(false);
        if (!within.IsSuccess) return within.PassUp<IReadOnlyList<IDescriptionImplementationConfiguration>>();

        DescriptionsLog<DescriptionService>.Saving(_logger, key.AsName());
        var texts = DescriptionParts.Split(text, _partLength);
        var parts = new List<IDescriptionImplementationConfiguration>(texts.Count);
        for (var i = 0; i < texts.Count; i++)
        {
            parts.Add(new DescriptionImplementationConfiguration
            {
                Name = key.AsName(i + 1),
                DescriptionType = key.Type,
                DescriptionSubType = key.SubType,
                ThingId = key.ThingId,
                Language = key.Language,
                Ordinal = i + 1,
                ThingName = thingName,
                OwnerName = owner?.Name,
                OwnerId = owner?.Id,
                Text = texts[i],
            });
        }

        return Result<IReadOnlyList<IDescriptionImplementationConfiguration>>.Succeeded(parts);
    }

    // The one limit on a description's length, judged before anything of it is written (FDW-8303): what the caller's settings state, else what the service type
    // declares; 0 is no limit. A value that is neither, or none at all, refuses the save and is never read as no limit.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WithinMaximumLength(DescriptionKey key, string text, CancellationToken cancellationToken)
    {
        const string name = SettingDefinitions.DescriptionMaximumLength;
        var read = await _settings.Read<string>(name, _authentication.Current?.ActiveTenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
            return read.PassUp<string>().WithoutValue();

        object? inForce = null;
        if (found.TryGetValue(out var stated))
            inForce = stated;
        else if (ServiceTypeDefaults.TryResolve(_declaring, name, out var declared))
            inForce = declared;

        var written = Convert.ToString(inForce, CultureInfo.InvariantCulture);
        if (!int.TryParse(written, NumberStyles.Integer, CultureInfo.InvariantCulture, out var maximum) || maximum < 0)
        {
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionMaximumLengthInvalid"), _logger, ResultDetails.Create("setting", name, "value", written ?? string.Empty));
        }

        return maximum == 0 || text.Length <= maximum
            ? Result.Succeeded()
            : Failure.From(DescriptionsResultCodes.ByName("DescriptionTextTooLong"), _logger, ResultDetails.Create("type", key.Type, "thingId", key.ThingId.ToString("D"), "language", key.Language)
                    .With("length", text.Length.ToString(CultureInfo.InvariantCulture))
                    .With("maximum", maximum.ToString(CultureInfo.InvariantCulture)));
    }

    // The current descriptions a filter selects are read on the unit, and each is deleted in it, except the things named. Answers how many rows it removed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> RemoveRows(
        IReadOnlyList<FilterCondition> conditions, IReadOnlyCollection<Guid> keepThingIds, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var read = await _descriptions.ReadCurrent(Current(conditions), unit, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows) return read.PassUp<int>();

        var removed = 0;
        foreach (var row in rows)
        {
            if (keepThingIds.Contains(row.ThingId)) continue;

            var deleted = await _descriptions.Delete(row.Id, unit, cancellationToken).ConfigureAwait(false);
            if (!deleted.IsSuccess) return deleted.PassUp<int>();

            removed++;
            DescriptionsLog<DescriptionService>.Deleted(_logger, row.Name);
        }

        return Result<int>.Succeeded(removed);
    }

    private static FilterCondition Equal(string property, object value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value };

    private static FilterCondition Above(string property, int value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("GreaterThan"), Value = value };

    // The four parts of a key: every part of one description.
    private static List<FilterCondition> PartsOf(DescriptionKey key)
        =>
        [
            Equal(nameof(DescriptionDomainConfiguration.DescriptionType), key.Type),
            Equal(nameof(DescriptionDomainConfiguration.DescriptionSubType), key.SubType),
            Equal(nameof(DescriptionDomainConfiguration.ThingId), key.ThingId),
            Equal(nameof(DescriptionDomainConfiguration.Language), key.Language),
        ];

    private static FilterGroup Of(string type, string subType, Guid thingId, string language)
        => new()
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                Equal(nameof(DescriptionDomainConfiguration.DescriptionType), type),
                Equal(nameof(DescriptionDomainConfiguration.DescriptionSubType), subType),
                Equal(nameof(DescriptionDomainConfiguration.ThingId), thingId),
                Equal(nameof(DescriptionDomainConfiguration.Language), language),
            ],
        };

    private static FilterExpression Current(IReadOnlyList<FilterCondition> conditions)
        => new()
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    .. conditions,
                    Equal("IsCurrent", true),
                    Equal("IsDeleted", false),
                ]
            }
        };

    // The four parts of a key, each refused by name before anything is read or written.
    [ReturnsResultCodeRange(21400, 21403)]
    private Result Check(DescriptionKey key)
    {
        var thing = CheckThing(key.Type, key.ThingId);
        if (!thing.IsSuccess) return thing;

        if (string.IsNullOrWhiteSpace(key.SubType) || ReferenceEquals(DescriptionSubTypes.ByName(key.SubType), DescriptionSubTypes.NotFound))
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionSubTypeUnknown"), _logger, ResultDetails.Create("subType", key.SubType));

        return string.IsNullOrWhiteSpace(key.Language)
            ? Failure.From(DescriptionsResultCodes.ByName("DescriptionLanguageMissing"), _logger, ResultDetails.Create("type", key.Type, "thingId", key.ThingId.ToString("D")))
            : Result.Succeeded();
    }

    // The names a search shows: the thing's always, and the owner's exactly when the type has one.
    [ReturnsResultCodeRange(21405, 21407)]
    private Result CheckNames(DescriptionKey key, string thingName, DescriptionOwner? owner)
    {
        if (string.IsNullOrWhiteSpace(thingName))
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionThingNameMissing"), _logger, ResultDetails.Create("type", key.Type, "thingId", key.ThingId.ToString("D")));

        var hasOwner = DescriptionTypes.ByName(key.Type).HasOwner;
        if (hasOwner && (owner is null || owner.Id == Guid.Empty || string.IsNullOrWhiteSpace(owner.Name)))
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionOwnerMissing"), _logger, ResultDetails.Create("type", key.Type, "thingId", key.ThingId.ToString("D")));

        return !hasOwner && owner is not null
            ? Failure.From(DescriptionsResultCodes.ByName("DescriptionOwnerNotExpected"), _logger, ResultDetails.Create("type", key.Type, "thingId", key.ThingId.ToString("D"), "ownerName", owner.Name))
            : Result.Succeeded();
    }

    // A row that names an owner has both its Id and its name; one that names neither has no owner.
    private static DescriptionOwner? OwnerOf(Guid? ownerId, string? ownerName)
        => ownerId is { } id && ownerName is not null ? new DescriptionOwner(id, ownerName) : null;

    [ReturnsResultCodes(21400)]
    private Result CheckType(string type)
        => string.IsNullOrWhiteSpace(type) || ReferenceEquals(DescriptionTypes.ByName(type), DescriptionTypes.NotFound)
            ? Failure.From(DescriptionsResultCodes.ByName("DescriptionTypeUnknown"), _logger, ResultDetails.Create("type", type))
            : Result.Succeeded();

    [ReturnsResultCodes(21400, 21402)]
    private Result CheckThing(string type, Guid thingId)
    {
        var known = CheckType(type);
        if (!known.IsSuccess) return known;

        return thingId == Guid.Empty
            ? Failure.From(DescriptionsResultCodes.ByName("DescriptionThingMissing"), _logger, ResultDetails.Create("type", type))
            : Result.Succeeded();
    }
}
