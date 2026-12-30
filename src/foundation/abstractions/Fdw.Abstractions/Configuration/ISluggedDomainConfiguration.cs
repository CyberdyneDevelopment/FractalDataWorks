namespace Fdw.Configuration;

/// <summary>
/// A domain record that carries a slug beside its name, so a member is found by either.
/// </summary>
/// <remarks>
/// A domain's provider reads a member by text with one search. When the domain's record implements this, the search matches the
/// name or the slug; when it does not, it matches the name. There is no read by slug beside it.
/// <para>
/// Slug is a list field, so it is in three places: this record, the implementation class (a read stamps the record's fields on it by
/// name, and fails when one is missing) and the fields the domain's container declares.
/// </para>
/// <para>
/// A write matches the name and the Id, never the slug. After a read by slug, pass the record's Name to the write: the text the
/// caller typed would rename the member to its slug.
/// </para>
/// </remarks>
public interface ISluggedDomainConfiguration : IDomainConfiguration
{
    /// <summary>Gets or sets the member's slug: the text a URL carries for it.</summary>
    string Slug { get; set; }
}
