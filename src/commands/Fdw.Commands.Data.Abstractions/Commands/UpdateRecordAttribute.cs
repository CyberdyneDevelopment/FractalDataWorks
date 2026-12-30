using System;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// Declares a type built only to update (FDW-8698): every property it has is a field it sets, and a read never returns it. An update whose record is one
/// writes the fields it carries, as a statement of its own shape.
/// </summary>
/// <remarks>
/// A record a read returns never carries this: its read may have withheld a field, and writing it back would set that field to its default. Such an update
/// states its fields (<see cref="IStatedFieldsCommand"/>). See <see cref="UpdateScope"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class UpdateRecordAttribute : Attribute
{
}
