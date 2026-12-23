using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The data test keywords (FDW-9686): the words a step line begins with, each owning the grammar of its line. A host adds a keyword by adding an
/// option of this collection; nothing in the core changes. <see cref="DataTestVocabulary.Build"/> checks them before any feature is read.
/// </summary>
[TypeCollection(typeof(DataTestKeywordBase), typeof(IDataTestKeyword), typeof(DataTestKeywords))]
public abstract partial class DataTestKeywords : TypeCollectionBase<DataTestKeywordBase, IDataTestKeyword>
{
}
