using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tags.Abstractions;
using Fdw.Services.Tags.Configuration;
using Fdw.Services.Tags.Logging;
using Fdw.Services.Tags.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tags;

/// <summary>
/// The Tags service. A tag is a domain row (<c>tag.Tag</c>) made through the tag provider; a link between a thing and a tag is one row of the
/// kind's own link table, inserted or retired through the kind's link store. Nothing here is defaulted: a missing input is a failed result
/// that names it.
/// </summary>
public sealed class TagService : ITagService
{
    private const int NameMaxLength = 100;
    private const string DomainName = "Tag";

    private readonly ITagConfigurationProvider _tags;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly ITagScope _scope;
    private readonly ICitedConfigurations _cited;
    private readonly string _dataStoreName;
    private readonly ILogger<TagService> _logger;

    /// <summary>Initializes a new instance of the <see cref="TagService"/> class.</summary>
    /// <param name="tags">Reads and writes the tags.</param>
    /// <param name="gateways">Supplies the gateway onto the configuration store, for the link tables.</param>
    /// <param name="scope">Decides whether a tag may be put on a thing.</param>
    /// <param name="cited">Says whether the thing a tag is put on exists, by the domain its option of TaggableKinds cites.</param>
    /// <param name="dataStoreName">The configuration connection the tag and link tables live on.</param>
    /// <param name="logger">The logger.</param>
    public TagService(
        ITagConfigurationProvider tags,
        IConfigurationGatewayProvider gateways,
        ITagScope scope,
        ICitedConfigurations cited,
        string dataStoreName,
        ILogger<TagService>? logger = null)
    {
        _tags = tags;
        _gateways = gateways;
        _scope = scope;
        _cited = cited;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<TagService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<TagDomainConfiguration>> Create(
        string name, string ownerKind, Guid ownerId, string? description, CancellationToken cancellationToken = default)
    {
        var valid = ValidName(name);
        if (!valid.IsSuccess) return valid.PassUp<TagDomainConfiguration>();

        // Whether the name is held is Lookup's question: a name nobody holds is an answer with no tag, not a refusal, and a failed read is passed up as it
        // came. Find is the other question, "give me this tag", whose missing tag is a refusal and writes TagNotFound's line (FDW-8856).
        var held = await Lookup(name, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue)) return held.PassUp<TagDomainConfiguration>();

        if (heldValue is { } existing)
            return Refuse("TagNameTaken", "name", name, "ownerKind", existing.OwnerKind, "ownerId", existing.OwnerId.ToString("D"));

        var saved = await _tags.Save<ITagImplementationConfiguration>(
            new TagImplementationConfiguration { Name = name, Description = description, OwnerKind = ownerKind, OwnerId = ownerId },
            DomainName, DomainName, name, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? await Find(name, cancellationToken).ConfigureAwait(false) : saved.PassUp<TagDomainConfiguration>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(string name, CancellationToken cancellationToken = default)
    {
        var tag = await Find(name, cancellationToken).ConfigureAwait(false);
        if (!tag.HasSucceeded(out var tagValue) || tagValue is not { } found) return tag.PassUp();

        var retired = await RetireLinks(found, cancellationToken).ConfigureAwait(false);
        return !retired.IsSuccess ? retired : await _tags.Delete(found.Id, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Link(string kind, Guid thingId, string tagName, CancellationToken cancellationToken = default)
    {
        var target = Resolve(kind);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } resolved) return target.PassUp();

        var tag = await Find(tagName, cancellationToken).ConfigureAwait(false);
        if (!tag.HasSucceeded(out var tagValue) || tagValue is not { } found) return tag.PassUp();

        // The thing's key is a citation, not a foreign key, for a domain whose row's Id is unique among current rows only (FDW-6221).
        var cited = await _cited.StateOf(resolved.Kind.Cites, thingId, cancellationToken).ConfigureAwait(false);
        if (!cited.HasSucceeded(out var citedValue)) return cited.PassUp();
        if (citedValue == CitedStates.Absent) return Refuse("TagThingNotFound", "kind", kind, "thingId", thingId.ToString("D"));
        if (citedValue == CitedStates.Retired) return Refuse("TagThingRetired", "kind", kind, "thingId", thingId.ToString("D"));

        var allowed = await _scope.Allows(found, resolved.Kind, thingId, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess) return allowed;

        var links = await resolved.Store.ForThing(resolved.Gateway, resolved.Kind, _dataStoreName, thingId, cancellationToken).ConfigureAwait(false);
        if (!links.HasSucceeded(out var linksValue) || linksValue is not { } current) return links.PassUp();
        if (current.Any(link => link.TagId == found.Id)) return Refuse("TagLinkExists", "kind", kind, "thingId", thingId.ToString("D"), "name", tagName);

        TagsLog<TagService>.Linking(_logger, tagName, kind, thingId);
        var inserted = await resolved.Store.Insert(resolved.Gateway, resolved.Kind, _dataStoreName, thingId, found.Id, cancellationToken).ConfigureAwait(false);
        if (inserted.IsSuccess) TagsLog<TagService>.Linked(_logger, tagName, kind, thingId);
        return inserted.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Unlink(string kind, Guid thingId, string tagName, CancellationToken cancellationToken = default)
    {
        var target = Resolve(kind);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } resolved) return target.PassUp();

        var tag = await Find(tagName, cancellationToken).ConfigureAwait(false);
        if (!tag.HasSucceeded(out var tagValue) || tagValue is not { } found) return tag.PassUp();

        var links = await resolved.Store.ForThing(resolved.Gateway, resolved.Kind, _dataStoreName, thingId, cancellationToken).ConfigureAwait(false);
        if (!links.HasSucceeded(out var linksValue) || linksValue is not { } current) return links.PassUp();

        var held = current.FirstOrDefault(link => link.TagId == found.Id);
        if (held is null) return Refuse("TagLinkAbsent", "kind", kind, "thingId", thingId.ToString("D"), "name", tagName);

        var retired = await resolved.Store.Retire(resolved.Gateway, resolved.Kind, _dataStoreName, held.LinkId, cancellationToken).ConfigureAwait(false);
        if (retired.IsSuccess) TagsLog<TagService>.Unlinked(_logger, tagName, kind, thingId);
        return retired.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<string>>> TagsOf(string kind, Guid thingId, CancellationToken cancellationToken = default)
    {
        var target = Resolve(kind);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } resolved) return target.PassUp<IReadOnlyList<string>>();

        var links = await resolved.Store.ForThing(resolved.Gateway, resolved.Kind, _dataStoreName, thingId, cancellationToken).ConfigureAwait(false);
        if (!links.HasSucceeded(out var linksValue) || linksValue is not { } current) return links.PassUp<IReadOnlyList<string>>();
        if (current.Count == 0) return Result<IReadOnlyList<string>>.Succeeded([]);

        var tags = await _tags.Get(current.Select(link => link.TagId).ToArray(), cancellationToken).ConfigureAwait(false);
        return tags.HasSucceeded(out var tagsValue) && tagsValue is { } rows
            ? Result<IReadOnlyList<string>>.Succeeded([.. rows.Select(tag => tag.Name).Order(StringComparer.OrdinalIgnoreCase)])
            : tags.PassUp<IReadOnlyList<string>>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<TagDomainConfiguration>> Get(string name, CancellationToken cancellationToken = default)
        => Find(name, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>> TagsByThing(string kind, CancellationToken cancellationToken = default)
    {
        var target = Resolve(kind);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } resolved) return target.PassUp<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>();

        var links = await resolved.Store.ForKind(resolved.Gateway, resolved.Kind, _dataStoreName, cancellationToken).ConfigureAwait(false);
        if (!links.HasSucceeded(out var linksValue) || linksValue is not { } current) return links.PassUp<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>();
        if (current.Count == 0) return Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>.Succeeded(new Dictionary<Guid, IReadOnlyList<string>>());

        var tags = await _tags.Get(current.Select(link => link.TagId).Distinct().ToArray(), cancellationToken).ConfigureAwait(false);
        if (!tags.HasSucceeded(out var tagsValue) || tagsValue is not { } rows) return tags.PassUp<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>();

        var names = rows.ToDictionary(tag => tag.Id, tag => tag.Name);
        IReadOnlyDictionary<Guid, IReadOnlyList<string>> byThing = current
            .Where(link => names.ContainsKey(link.TagId))
            .GroupBy(link => link.ThingId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)[.. group.Select(link => names[link.TagId]).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)]);
        return Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>.Succeeded(byThing);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<Guid>>> ThingsOf(string kind, IReadOnlyList<string> tagNames, CancellationToken cancellationToken = default)
    {
        var target = Resolve(kind);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } resolved) return target.PassUp<IReadOnlyList<Guid>>();

        IEnumerable<Guid>? carrying = null;
        foreach (var tagName in tagNames)
        {
            var tag = await Find(tagName, cancellationToken).ConfigureAwait(false);
            if (!tag.HasSucceeded(out var tagValue) || tagValue is not { } found) return tag.PassUp<IReadOnlyList<Guid>>();

            var links = await resolved.Store.ForTag(resolved.Gateway, resolved.Kind, _dataStoreName, found.Id, cancellationToken).ConfigureAwait(false);
            if (!links.HasSucceeded(out var linksValue) || linksValue is not { } current) return links.PassUp<IReadOnlyList<Guid>>();

            var things = current.Select(link => link.ThingId);
            carrying = carrying is null ? things : carrying.Intersect(things);
        }

        return Result<IReadOnlyList<Guid>>.Succeeded([.. (carrying ?? []).Distinct()]);
    }

    // The tag with this name, as the list shows it, or the refusal that no tag of that name is visible. A failed read is not that refusal: it is passed up
    // with its own code, category and message (FDW-8951).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TagDomainConfiguration>> Find(string name, CancellationToken cancellationToken)
    {
        var found = await Lookup(name, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<TagDomainConfiguration>();

        return foundValue is { } tag
            ? Result<TagDomainConfiguration>.Succeeded(tag)
            : Refuse("TagNotFound", "name", name);
    }

    // The tag with this name, read through the domain provider and then as its domain row by its Id: success with no value when no tag of that name is
    // visible, and the failure of a read that failed. Whether to refuse an absent tag is the caller's question, as it is for every Find of the platform.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TagDomainConfiguration?>> Lookup(string name, CancellationToken cancellationToken)
    {
        var implementation = await _tags.Get(name, cancellationToken).ConfigureAwait(false);
        if (!implementation.HasSucceeded(out var implementationValue)) return implementation.PassUp<TagDomainConfiguration?>();
        if (implementationValue is not { } named) return Result<TagDomainConfiguration?>.NoValue();

        var rows = await _tags.Get(new[] { named.Id }, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<TagDomainConfiguration?>();

        return (rowsValue is { Count: 1 } one ? one[0] : null) is { } found
            ? Result<TagDomainConfiguration?>.Succeeded(found)
            : Result<TagDomainConfiguration?>.NoValue();
    }

    // Retires every current link of the tag in every taggable kind. A failure stops here, and running the delete again continues.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireLinks(TagDomainConfiguration tag, CancellationToken cancellationToken)
    {
        foreach (var kind in TaggableKinds.All())
        {
            var target = Resolve(kind.Name);
            if (!target.HasSucceeded(out var targetValue) || targetValue is not { } resolved) return target.PassUp();

            TagsLog<TagService>.RetiringLinks(_logger, tag.Name, kind.Name);
            var links = await resolved.Store.ForTag(resolved.Gateway, kind, _dataStoreName, tag.Id, cancellationToken).ConfigureAwait(false);
            if (!links.HasSucceeded(out var linksValue) || linksValue is not { } current) return links.PassUp();

            foreach (var link in current)
            {
                var retired = await resolved.Store.Retire(resolved.Gateway, kind, _dataStoreName, link.LinkId, cancellationToken).ConfigureAwait(false);
                if (!retired.IsSuccess) return retired.PassUp();
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<TagLinkTarget> Resolve(string kindName)
    {
        var kind = TaggableKinds.ByName(kindName);
        var store = TagLinkStores.ByName(kindName);
        if (ReferenceEquals(kind, TaggableKinds.NotFound) || ReferenceEquals(store, TagLinkStores.NotFound))
        {
            return Refuse("TaggableKindUnknown", "kind", kindName);
        }

        var gateway = _gateways.Get(_dataStoreName);
        return gateway.HasSucceeded(out var gatewayValue) && gatewayValue is { } connection
            ? Result<TagLinkTarget>.Succeeded(new TagLinkTarget(kind, (TagLinkStoreBase)store, connection))
            : gateway.PassUp<TagLinkTarget>();
    }

    [ReturnsResultCodes(21302)]
    private Result<bool> ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Refuse("TagNameInvalid", "name", name ?? string.Empty, "reason", "it is blank");
        return name.Length > NameMaxLength
            ? Refuse("TagNameInvalid", "name", name, "reason", $"it is longer than {NameMaxLength} characters")
            : Result<bool>.Succeeded(true);
    }

    // A refusal under the tags' own code: a Failure, which each caller answers as its own result.
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(code), Collection = typeof(TagsResultCodes))]
    private Failure Refuse(string code, params object[] details)
        => Failure.From(TagsResultCodes.ByName(code), _logger, TagDetails.Of(details));
}
