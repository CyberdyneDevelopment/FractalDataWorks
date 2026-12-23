using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// <c>Then</c>, the outcome keyword: what must hold. Its phrases: <c>"&lt;dataSet&gt;" holds &lt;comparison&gt; &lt;count&gt; rows</c> (or
/// <c>row</c>), the comparison exactly, at least or at most; <c>no rows of "&lt;dataSet&gt;" match &lt;filter&gt;</c>; <c>the column
/// "&lt;column&gt;" of "&lt;dataSet&gt;" equals "&lt;value&gt;"</c>. Three read a container by its address, <c>store/path/container</c>:
/// <c>no two rows of the container "&lt;address&gt;" share "&lt;fields&gt;"</c>, with <c>that match &lt;filter&gt;</c> before <c>share</c> to read
/// some rows only; <c>no row of the container "&lt;address&gt;" is empty in "&lt;column&gt;"</c>; <c>every "&lt;fields&gt;" of the container
/// "&lt;address&gt;" is held by "&lt;referencedFields&gt;" of the container "&lt;referencedAddress&gt;"</c>.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "Then")]
public sealed class ThenDataTestKeyword : DataTestKeywordBase
{
    private IReadOnlyList<DataTestPhrase>? _phrases;

    /// <summary>Initializes a new instance of the <see cref="ThenDataTestKeyword"/> class.</summary>
    public ThenDataTestKeyword()
        : base("Then", [new DataTestKeywordWord("en", "Then")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Outcome;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases ??=
    [
        RowCount("{dataSet} holds {comparison} {count} rows"),
        RowCount("{dataSet} holds {comparison} {count} row"),
        new DataTestPhrase("no rows of {dataSet} match {filter}", [DataTestParameters.dataSet, DataTestParameters.filter],
            arguments => new DataTestNoRowsMatchStep(
                arguments.Value<string>(DataTestParameters.dataSet), arguments.Value<string>(DataTestParameters.filter))),
        new DataTestPhrase("the column {column} of {dataSet} equals {value}",
            [DataTestParameters.column, DataTestParameters.dataSet, DataTestParameters.value],
            arguments => new DataTestColumnEqualsStep(
                arguments.Value<string>(DataTestParameters.dataSet), arguments.Value<string>(DataTestParameters.column),
                arguments.Value<string>(DataTestParameters.value))),
        new DataTestPhrase("no two rows of the container {address} share {fields}", [DataTestParameters.address, DataTestParameters.fields],
            arguments => new DataTestNoRepeatedValuesStep(
                arguments.Value<DataTestContainerAddress>(DataTestParameters.address),
                arguments.Value<IReadOnlyList<string>>(DataTestParameters.fields), filter: null)),
        new DataTestPhrase("no two rows of the container {address} that match {filter} share {fields}",
            [DataTestParameters.address, DataTestParameters.filter, DataTestParameters.fields],
            arguments => new DataTestNoRepeatedValuesStep(
                arguments.Value<DataTestContainerAddress>(DataTestParameters.address),
                arguments.Value<IReadOnlyList<string>>(DataTestParameters.fields), arguments.Value<string>(DataTestParameters.filter))),
        new DataTestPhrase("no row of the container {address} is empty in {column}", [DataTestParameters.address, DataTestParameters.column],
            arguments => new DataTestNoEmptyFieldStep(
                arguments.Value<DataTestContainerAddress>(DataTestParameters.address), arguments.Value<string>(DataTestParameters.column))),
        new DataTestPhrase("every {fields} of the container {address} is held by {referencedFields} of the container {referencedAddress}",
            [DataTestParameters.fields, DataTestParameters.address, DataTestParameters.referencedFields, DataTestParameters.referencedAddress],
            arguments => new DataTestReferencedValuesStep(
                arguments.Value<DataTestContainerAddress>(DataTestParameters.address),
                arguments.Value<IReadOnlyList<string>>(DataTestParameters.fields),
                arguments.Value<DataTestContainerAddress>(DataTestParameters.referencedAddress),
                arguments.Value<IReadOnlyList<string>>(DataTestParameters.referencedFields))),
    ];

    /// <summary>A row count phrase: Then and Expect read the same step, each by its own words.</summary>
    /// <param name="pattern">The phrase's pattern.</param>
    /// <returns>The phrase.</returns>
    internal static DataTestPhrase RowCount(string pattern)
        => new(pattern, [DataTestParameters.dataSet, DataTestParameters.comparison, DataTestParameters.count],
            arguments => new DataTestRowCountStep(
                arguments.Value<string>(DataTestParameters.dataSet), arguments.Value<IDataTestRowCountComparison>(DataTestParameters.comparison),
                arguments.Value<long>(DataTestParameters.count)));
}
