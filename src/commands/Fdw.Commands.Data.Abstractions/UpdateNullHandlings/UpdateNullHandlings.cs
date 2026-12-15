using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// The ways an update treats a null value on its record (FDW-8719): <c>Write</c> and <c>Skip</c>. An update states one with its field selection;
/// nothing chooses for it.
/// </summary>
[TypeCollection(typeof(UpdateNullHandlingBase), typeof(UpdateNullHandlingBase), typeof(UpdateNullHandlings))]
[ExcludeFromCodeCoverage]
public abstract partial class UpdateNullHandlings : TypeCollectionBase<UpdateNullHandlingBase, UpdateNullHandlingBase>
{
}
