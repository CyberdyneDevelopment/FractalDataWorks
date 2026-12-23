using System;
using System.Collections.Generic;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>
/// What each key type of <c>Fdw.Data.Abstractions.KeyTypes</c> promises of the rows. The types are written by name here, because a generator does
/// not load the collection; a test goes through every option of the collection, so a type added without a rule here fails it.
/// </summary>
internal static class DataTestSchemaKeyRules
{
    // Unique over every row of the container.
    private static readonly HashSet<string> UniqueOverAllRows = new(StringComparer.Ordinal) { "Physical", "Surrogate" };

    // Unique among the current rows: a container that keeps versions holds the value once more in each earlier one.
    private static readonly HashSet<string> UniqueAmongCurrentRows = new(StringComparer.Ordinal) { "Logical", "PrimaryKey", "Natural" };

    // Only a reference: without a referenced key the declaration is not complete.
    private static readonly HashSet<string> OnlyReferences = new(StringComparer.Ordinal) { "Foreign", "ValuesFrom" };

    // Metadata: the type states no constraint, so its rows promise nothing.
    private static readonly HashSet<string> PromisesNothing = new(StringComparer.Ordinal) { "Join", "PropertyCollection" };

    public static bool Knows(string type)
        => UniqueOverAllRows.Contains(type) || UniqueAmongCurrentRows.Contains(type) || OnlyReferences.Contains(type) || PromisesNothing.Contains(type);

    public static bool MustReference(string type) => OnlyReferences.Contains(type);

    /// <summary>Whether the values of a key are held by another key's container.</summary>
    public static bool IsReference(DataTestSchemaKey key) => key.ReferencedKeyId.Length > 0 && !PromisesNothing.Contains(key.Type);

    /// <summary>Whether a key's values are unique, over every row or among the current ones. A key that references another repeats its values.</summary>
    public static bool IsUnique(DataTestSchemaKey key)
        => key.ReferencedKeyId.Length == 0 && (UniqueOverAllRows.Contains(key.Type) || UniqueAmongCurrentRows.Contains(key.Type));

    public static bool ReadsCurrentRowsOnly(DataTestSchemaKey key) => UniqueAmongCurrentRows.Contains(key.Type);
}
