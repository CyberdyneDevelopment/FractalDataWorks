namespace Fdw.Services.Configuration;

/// <summary>
/// A searchable domain whose lists read each thing's own description in the query that reads its row (FDW-8143), in place of a second read.
/// </summary>
/// <typeparam name="TRecord">
/// The record that takes the text: the implementation record a composed list hands out, or the domain record a domain-table list hands out.
/// </typeparam>
/// <remarks>
/// The base reads the text for every read of such a provider that fills members, one thing or many; the provider's read observer reads only what the things
/// contain.
/// </remarks>
public interface IConfigurationOwnText<in TRecord> : IConfigurationListSearch
{
    /// <summary>Gives a record its own description.</summary>
    /// <param name="record">The record.</param>
    /// <param name="text">The text, its parts put together.</param>
    void SetOwnText(TRecord record, string text);
}
