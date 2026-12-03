using System.Collections.Generic;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// A write that states the fields it sets (FDW-8698): a translator writes exactly those and no other field of its record.
/// </summary>
/// <remarks>
/// Why a write states its fields: a read returns only the fields its datum types say (<c>IContainerSchema.GetReturnedFields</c>), so a record read and
/// then written back holds defaults where its read withheld a field. Writing the whole record set every such field to its default. See <see cref="UpdateScope"/>.
/// </remarks>
public interface IStatedFieldsCommand : IDataCommand
{
    /// <summary>Gets the fields the write sets, or <see langword="null"/> when it states none.</summary>
    IReadOnlyList<string>? Sets { get; }
}
