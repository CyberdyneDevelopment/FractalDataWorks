using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The erased surface of a domain's configuration provider: what a caller holding no type argument
/// can ask of it.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDomainConfigurationProvider
{
    /// <summary>Gets the container this provider reads its domain rows from, <c>path.table</c> (for the data set domain, <c>data.DataSet</c>): the key a citation of this domain names.</summary>
    string Container { get; }

    /// <summary>Says whether every implementation attached to this domain was accepted (FDW-8314).</summary>
    /// <returns>
    /// Success when every attach was accepted, or when none was made. Otherwise the refusal <c>Register</c> answered for the first refused attach,
    /// by implementation name, passed on whole. A host checks this at start (<c>AttachesAtStart</c>), so a domain that cannot save or read an
    /// implementation stops the host before its first use.
    /// </returns>
    Result AttachedImplementations();

    /// <summary>Says where the member with a durable id stands in this domain, from its domain row alone.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success with <see cref="CurrentCitedState"/> when a current member has the id; <see cref="RetiredCitedState"/> when only a version that is not current
    /// does; <see cref="AbsentCitedState"/> when no version does. A failure when a read failed.
    /// </returns>
    Task<Result<ICitedState>> StateOf(Guid id, CancellationToken cancellationToken = default);

    /// <summary>States the tenant of a current member, read from the tenant column of its domain row (FDW-8979).</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success with the tenant of the current row the reader can see. A failure when a read failed, when no current row has the id, or when the row states no tenant:
    /// none is made up.
    /// </returns>
    Task<Result<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Gets a configured member's implementation configuration by name.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configuration; a failure when the read failed; a success with no value when the member is not there. A caller tells the three apart with <see cref="AbsentValueExtensions.WhenAbsent{T}"/>.</returns>
    Task<Result<IImplementationConfiguration>> Get(string name, CancellationToken ct = default);

    /// <summary>Gets a configured member's implementation configuration by durable id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configuration; a failure when the read failed; a success with no value when the member is not there. A caller tells the three apart with <see cref="AbsentValueExtensions.WhenAbsent{T}"/>.</returns>
    Task<Result<IImplementationConfiguration>> Get(Guid id, CancellationToken ct = default);

    /// <summary>Writes a configured member: its domain row if there is not one, then its implementation.</summary>
    /// <param name="implementationConfiguration">The configuration to write.</param>
    /// <param name="domain">The domain this member belongs to.</param>
    /// <param name="implementationName">Which implementation this is; it selects the provider that writes it.</param>
    /// <param name="name">The member's name, which the domain row carries.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success, or a structured failure.</returns>
    Task<Result> Save(
        IImplementationConfiguration implementationConfiguration,
        string domain,
        string implementationName,
        string name,
        CancellationToken ct = default);

    /// <summary>Writes a configured member that already exists; it never creates one.</summary>
    /// <param name="implementationConfiguration">The configuration to write.</param>
    /// <param name="domain">The domain this member belongs to.</param>
    /// <param name="implementationName">Which implementation this is; it selects the provider that writes it.</param>
    /// <param name="name">The member's name, which the domain row carries.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success; a not-found failure when the provider holds no member the record identifies (a row that is not there is not updated); or another structured failure.</returns>
    Task<Result> Update(
        IImplementationConfiguration implementationConfiguration,
        string domain,
        string implementationName,
        string name,
        CancellationToken ct = default);

    /// <summary>Deletes a configured member by durable id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success; a not-found failure when the provider holds no member with that id or name (a row that is not there is not deleted); or another structured failure.</returns>
    Task<Result> Delete(Guid id, CancellationToken ct = default);

    /// <summary>Deletes a configured member by name.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success; a not-found failure when the provider holds no member with that id or name (a row that is not there is not deleted); or another structured failure.</returns>
    Task<Result> Delete(string name, CancellationToken ct = default);
}

/// <summary>
/// Supplies the configured members of one domain, resolving each to the implementation its domain
/// row names.
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// A domain provider deals with more than one kind of implementation, which is what makes it a
/// domain: it reads the domain row, takes the implementation that row names and the row's own Id,
/// and passes them to the provider registered under that name. It never returns the domain record —
/// the record is how the implementation is found, not the answer.
/// <para>
/// This shares no ancestor with <see cref="IImplementationConfigurationProvider{TConfiguration}"/>.
/// The two read different tables and answer for different things; that their members line up is
/// what a caller sees, not a hierarchy.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDomainConfigurationProvider<TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets a configured member by name, or by slug where the domain's record carries one.</summary>
    /// <param name="name">The member's name, or its slug when the domain's record is an <see cref="ISluggedDomainConfiguration"/>.</param>
    /// <remarks>Every read by text matches the same way. A text that finds more than one member is refused. A write matches the name only.</remarks>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configured for that member; a failure when the read failed; a success with no value when the member is not there. A caller tells the three apart with <see cref="AbsentValueExtensions.WhenAbsent{T}"/>.</returns>
    Task<Result<TImplementationConfiguration>> Get(string name, CancellationToken ct = default);

    /// <summary>Gets a configured member by the domain row's durable id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configured for that member; a failure when the read failed; a success with no value when the member is not there. A caller tells the three apart with <see cref="AbsentValueExtensions.WhenAbsent{T}"/>.</returns>
    Task<Result<TImplementationConfiguration>> Get(Guid id, CancellationToken ct = default);

    /// <summary>Gets a configured member as it stood at an instant.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="asOf">The instant to read as of.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation in force at that instant, or a structured failure.</returns>
    /// <remarks>
    /// The instant reaches the implementation read too. Composing today's implementation onto a
    /// domain row read as of a past instant would answer an as-of question with a mixture of two
    /// versions, and say nothing about having done so.
    /// </remarks>
    Task<Result<TImplementationConfiguration>> Get(Guid id, DateTimeOffset asOf, CancellationToken ct = default);

    /// <summary>Gets every configured member of this domain.</summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Each member's implementation configuration, or a structured failure.</returns>
    Task<Result<IReadOnlyList<TImplementationConfiguration>>> Get(CancellationToken ct = default);

    /// <summary>Gets every configured member of this domain, each composed to a depth.</summary>
    /// <param name="levels">
    /// How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.
    /// Collections below that depth are left empty, which means not read.
    /// </param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Each member's implementation configuration, or a structured failure.</returns>
    /// <remarks>
    /// For a caller that needs every member but only part of each, such as a search across the
    /// members' containers that has no use for their fields. A caller that shows members a page at a
    /// time uses the paged read instead.
    /// </remarks>
    Task<Result<IReadOnlyList<TImplementationConfiguration>>> Get(int levels, CancellationToken ct = default);

    /// <summary>Gets every configured member of this domain composed to a depth, flat: not hung into trees (FDW-4449).</summary>
    /// <param name="levels">
    /// How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.
    /// </param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Every member, flat, or a structured failure.</returns>
    /// <remarks>
    /// For a caller that needs every member of a tree domain and rebuilds the tree it needs from the parent link in memory: it reads
    /// the domain in a fixed number of statements, where <see cref="Get(int, CancellationToken)"/> grows with the number of members.
    /// On the interface (FDW-4638) so a caller holds the domain's provider interface, never its concrete class.
    /// </remarks>
    Task<Result<IReadOnlyList<TImplementationConfiguration>>> GetFlat(int levels, CancellationToken ct = default);

    /// <summary>Gets a configured member by name, composed to a depth.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="levels">
    /// How many levels of child collections to read; see <see cref="ConfigurationLevels"/>. Collections
    /// below that depth are left empty, which means not read.
    /// </param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configured for that member, or a structured failure.</returns>
    Task<Result<TImplementationConfiguration>> Get(string name, int levels, CancellationToken ct = default);

    /// <summary>Gets a configured member by name, composed to a depth, reading only the child rows <paramref name="narrowing"/> allows (FDW-4328).</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="narrowing">Which rows of one kind of child collection to read. The collections it narrows hold those rows only, which is not the same as none.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configured for that member, or a structured failure.</returns>
    /// <remarks>
    /// For a caller that needs a few of a member's many children, such as two containers of a datastore of 500. A narrowed member is not the
    /// member: it is never written back and never kept as the member.
    /// </remarks>
    Task<Result<TImplementationConfiguration>> Get(string name, int levels, ChildNarrowing narrowing, CancellationToken ct = default);

    /// <summary>Gets a configured member by the domain row's durable id, composed to a depth.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The implementation configured for that member, or a structured failure.</returns>
    Task<Result<TImplementationConfiguration>> Get(Guid id, int levels, CancellationToken ct = default);

    /// <summary>Gets one page of this domain's members, in name order, composed as the page is enumerated.</summary>
    /// <param name="skip">How many members precede the page.</param>
    /// <param name="take">How many members the page holds at most.</param>
    /// <param name="levels">How many levels of child collections to read under each member.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>
    /// The page, or a structured failure when the page's rows could not be chosen. A member that fails
    /// to compose ends the page's enumeration and is reported through <see cref="ConfigurationPage{T}.Outcome"/>.
    /// </returns>
    Task<Result<ConfigurationPage<TImplementationConfiguration>>> Get(int skip, int take, int levels, CancellationToken ct = default);

    /// <summary>Gets one page of this domain's members as <see cref="Get(int, int, int, CancellationToken)"/> does, with what the caller states about the read (FDW-6124).</summary>
    /// <param name="skip">How many members precede the page.</param>
    /// <param name="take">How many members the page holds at most.</param>
    /// <param name="levels">How many levels of child collections to read under each member.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies, <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The page, or a structured failure when the page's rows could not be chosen.</returns>
    Task<Result<ConfigurationPage<TImplementationConfiguration>>> Get(int skip, int take, int levels, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets a configured member by name, composed to a depth, with what the caller states about the read (FDW-7326).</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies, <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them and runs no fill observer.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The result of the read, or a structured failure.</returns>
    /// <remarks>
    /// What the caller states is what is read: a read that states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> runs no fill of any kind, so a member another domain supplies
    /// (a description kept in the descriptions table) comes back empty, and empty there means not read, not has none. A record read this way is for reading: saving it, with
    /// <c>Save</c> or <c>Update</c>, is refused with a message that says to read the record whole first, because its empty member would otherwise remove the stored text. A reader
    /// that never shows the text and never saves what it read states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>; the overload without options reads whole.
    /// </remarks>
    Task<Result<TImplementationConfiguration>> Get(string name, int levels, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets a configured member by name, composed to a depth and narrowed, with what the caller states about the read (FDW-7326).</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="narrowing">Which rows of one kind of child collection to read.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies, <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them and runs no fill observer.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The result of the read, or a structured failure.</returns>
    /// <remarks>
    /// What the caller states is what is read: a read that states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> runs no fill of any kind, so a member another domain supplies
    /// (a description kept in the descriptions table) comes back empty, and empty there means not read, not has none. A record read this way is for reading: saving it, with
    /// <c>Save</c> or <c>Update</c>, is refused with a message that says to read the record whole first, because its empty member would otherwise remove the stored text. A reader
    /// that never shows the text and never saves what it read states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>; the overload without options reads whole.
    /// </remarks>
    Task<Result<TImplementationConfiguration>> Get(string name, int levels, ChildNarrowing narrowing, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets a configured member by the domain row's durable id, composed to a depth and narrowed, with what the caller states about the read (FDW-10875).</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="narrowing">Which rows of one kind of child collection to read.</param>
    /// <param name="options">What the read does beyond its rows, as in the narrowed read by name.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The result of the read, or a structured failure.</returns>
    Task<Result<TImplementationConfiguration>> Get(Guid id, int levels, ChildNarrowing narrowing, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets a configured member by the domain row's durable id, composed to a depth, with what the caller states about the read (FDW-7326).</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="levels">How many levels of child collections to read; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies, <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them and runs no fill observer.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The result of the read, or a structured failure.</returns>
    /// <remarks>
    /// What the caller states is what is read: a read that states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> runs no fill of any kind, so a member another domain supplies
    /// (a description kept in the descriptions table) comes back empty, and empty there means not read, not has none. A record read this way is for reading: saving it, with
    /// <c>Save</c> or <c>Update</c>, is refused with a message that says to read the record whole first, because its empty member would otherwise remove the stored text. A reader
    /// that never shows the text and never saves what it read states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>; the overload without options reads whole.
    /// </remarks>
    Task<Result<TImplementationConfiguration>> Get(Guid id, int levels, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets every configured member of this domain, composed to a depth, with what the caller states about the read (FDW-7326).</summary>
    /// <param name="levels">How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies, <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them and runs no fill observer.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The result of the read, or a structured failure.</returns>
    /// <remarks>
    /// What the caller states is what is read: a read that states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> runs no fill of any kind, so a member another domain supplies
    /// (a description kept in the descriptions table) comes back empty, and empty there means not read, not has none. A record read this way is for reading: saving it, with
    /// <c>Save</c> or <c>Update</c>, is refused with a message that says to read the record whole first, because its empty member would otherwise remove the stored text. A reader
    /// that never shows the text and never saves what it read states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>; the overload without options reads whole.
    /// </remarks>
    Task<Result<IReadOnlyList<TImplementationConfiguration>>> Get(int levels, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets every configured member of this domain flat, not hung into trees, with what the caller states about the read (FDW-7326).</summary>
    /// <param name="levels">How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies, <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them and runs no fill observer.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The result of the read, or a structured failure.</returns>
    /// <remarks>
    /// What the caller states is what is read: a read that states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> runs no fill of any kind, so a member another domain supplies
    /// (a description kept in the descriptions table) comes back empty, and empty there means not read, not has none. A record read this way is for reading: saving it, with
    /// <c>Save</c> or <c>Update</c>, is refused with a message that says to read the record whole first, because its empty member would otherwise remove the stored text. A reader
    /// that never shows the text and never saves what it read states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>; the overload without options reads whole.
    /// </remarks>
    Task<Result<IReadOnlyList<TImplementationConfiguration>>> GetFlat(int levels, ConfigurationReadOptions options, CancellationToken ct = default);

    /// <summary>Gets one child collection of a member, without reading the rest of it.</summary>
    /// <typeparam name="TChild">The type of the collection's items, as the member's implementation declares it.</typeparam>
    /// <param name="name">The member's name.</param>
    /// <param name="levels">How many levels of child collections to read under each item.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The member's items in that collection, or a structured failure.</returns>
    Task<Result<IReadOnlyList<TChild>>> Get<TChild>(string name, int levels, CancellationToken ct = default);

    /// <summary>Gets one child collection of a row inside a member, without reading the rest of the member.</summary>
    /// <typeparam name="TOwner">The owner row's type (a path, a container).</typeparam>
    /// <typeparam name="TChild">The type of the collection's items, as <typeparamref name="TOwner"/> declares it.</typeparam>
    /// <param name="name">The member's name, which selects the implementation that reads the collection.</param>
    /// <param name="ownerId">The owner row's durable id.</param>
    /// <param name="levels">How many levels of child collections to read under each item.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The owner's items in that collection, or a structured failure.</returns>
    Task<Result<IReadOnlyList<TChild>>> Get<TOwner, TChild>(string name, Guid ownerId, int levels, CancellationToken ct = default);

    /// <summary>Gets the members of this domain whose configuration matches a predicate.</summary>
    /// <typeparam name="T">The implementation to filter on.</typeparam>
    /// <param name="predicate">The test each configuration must satisfy.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The matching configurations, or a structured failure.</returns>
    /// <remarks>
    /// The caller supplies the type. A domain holds only its contract, so a predicate closed over
    /// that contract could test nothing but the name and the domain; naming the implementation is
    /// what lets the predicate reach the properties worth filtering on.
    /// </remarks>
    Task<Result<IReadOnlyList<T>>> Find<T>(Func<T, bool> predicate, CancellationToken ct = default)
        where T : TImplementationConfiguration;

    /// <summary>Writes a configured member: its domain row if there is not one, then its implementation.</summary>
    /// <typeparam name="T">The implementation configuration being written.</typeparam>
    /// <param name="implementationConfiguration">The configuration to write.</param>
    /// <param name="domain">The domain this member belongs to.</param>
    /// <param name="implementationName">Which implementation this is; it selects the provider that writes it.</param>
    /// <param name="name">The member's name, which the domain row carries.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success, or a structured failure.</returns>
    /// <remarks>
    /// One write rather than a create and an update: the name identifies the member, so an existing
    /// domain row carrying it is the row to hang from and only its absence mints a new one.
    /// </remarks>
    Task<Result> Save<T>(
        T implementationConfiguration,
        string domain,
        string implementationName,
        string name,
        CancellationToken ct = default)
        where T : TImplementationConfiguration;

    /// <summary>Writes a configured member that already exists; it never creates one.</summary>
    /// <typeparam name="T">The implementation configuration being written.</typeparam>
    /// <param name="implementationConfiguration">The configuration to write.</param>
    /// <param name="domain">The domain this member belongs to.</param>
    /// <param name="implementationName">Which implementation this is; it selects the provider that writes it.</param>
    /// <param name="name">The member's name, which the domain row carries.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success; a not-found failure when the provider holds no member the record identifies (a row that is not there is not updated); or another structured failure.</returns>
    /// <remarks>
    /// The sibling of <c>Save</c> for a caller that read a member and writes it back. The record identifies the member by its Id, or by the
    /// name when it carries none: a record whose Id names a member under another name renames that member, and a record whose Id names no
    /// member, or a name no row carries, is refused instead of minting a new member. A stale read (the row removed by a reset or a delete
    /// after the read) therefore cannot re-create the member, nor overwrite a member re-created under the same name.
    /// </remarks>
    Task<Result> Update<T>(
        T implementationConfiguration,
        string domain,
        string implementationName,
        string name,
        CancellationToken ct = default)
        where T : TImplementationConfiguration;

    /// <summary>Writes a configured member that does not exist yet; it never replaces one.</summary>
    /// <typeparam name="T">The implementation configuration being written.</typeparam>
    /// <param name="implementationConfiguration">The configuration to write.</param>
    /// <param name="domain">The domain this member belongs to.</param>
    /// <param name="implementationName">Which implementation this is; it selects the provider that writes it.</param>
    /// <param name="name">The member's name, which the domain row carries.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success; an already-exists failure when a member carries the name, or the record's Id names a member (nothing is written); or another structured failure.</returns>
    /// <remarks>
    /// The counterpart of <c>Update</c> for a caller that makes a member: <c>Save</c> is an upsert by name, so a create that used it wrote over
    /// the member already carrying the name. The check sits inside the write's unit of work, with the insert. Its read takes no lock under
    /// READ_COMMITTED_SNAPSHOT, so two creates of one name can both read none; the table's unique index on the current name then refuses the second
    /// insert, and that create answers already-exists as the check does (FDW-9487). A create route calls this, never <c>Save</c>.
    /// </remarks>
    Task<Result> Create<T>(
        T implementationConfiguration,
        string domain,
        string implementationName,
        string name,
        CancellationToken ct = default)
        where T : TImplementationConfiguration;

    /// <summary>Deletes a configured member by durable id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success; a not-found failure when the provider holds no member with that id or name (a row that is not there is not deleted); or another structured failure.</returns>
    Task<Result> Delete(Guid id, CancellationToken ct = default);

    /// <summary>Deletes a configured member by name.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success; a not-found failure when the provider holds no member with that id or name (a row that is not there is not deleted); or another structured failure.</returns>
    Task<Result> Delete(string name, CancellationToken ct = default);

    /// <summary>Registers the provider that supplies one implementation's own configuration.</summary>
    /// <typeparam name="T">The implementation provider being registered.</typeparam>
    /// <param name="name">The value a domain row carries to name this implementation.</param>
    /// <param name="implementationConfigurationProvider">The provider to dispatch to.</param>
    /// <returns>Success, or a failure naming why the provider could not be registered.</returns>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [RefusalKept]
    Result Register<T>(string name, T implementationConfigurationProvider);

    /// <summary>The implementation provider registered under <paramref name="implementationName"/>.</summary>
    /// <param name="implementationName">The implementation's name, as a domain row names it.</param>
    /// <returns>The registered provider, or a failure when none is registered under that name.</returns>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    Result<IImplementationConfigurationProvider<TImplementationConfiguration>> Implementation(string implementationName);
}
