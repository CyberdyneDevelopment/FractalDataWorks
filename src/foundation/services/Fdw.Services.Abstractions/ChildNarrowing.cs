using System;
using System.Collections.Generic;

namespace Fdw.Services.Abstractions;

/// <summary>
/// Narrows the rows of one kind of child collection a configuration read loads, to those whose property holds one of the values (FDW-4328).
/// </summary>
/// <remarks>
/// A read of a datastore composes every path, container, field and key of it. A caller that needs two containers of a store of 500 names them here
/// and the level whose rows are <see cref="ChildType"/> reads those and no others; the levels below read only the children of the rows that were read.
/// The narrowing applies at whatever depth <see cref="ChildType"/> is met and to no other kind of row. When <see cref="HeldType"/> is stated, the values are compared on
/// the rows of that kind a <see cref="ChildType"/> row holds, and a <see cref="ChildType"/> row is read when it holds one of them: a data container is found by the id of
/// a key it holds (FDW-9984), without the caller knowing the container's own id.
/// </remarks>
/// <param name="ChildType">The record type of the collection to narrow, for example the data container configuration.</param>
/// <param name="Property">The column the values are compared with, for example <c>Name</c>; a column of <paramref name="HeldType"/> when that is stated.</param>
/// <param name="Values">The values a row may hold; a row holding none of them is not read.</param>
/// <param name="HeldType">The record type of a collection of <paramref name="ChildType"/> the values are compared on, for example the data container key configuration; none to compare on the rows of <paramref name="ChildType"/> themselves.</param>
public sealed record ChildNarrowing(Type ChildType, string Property, IReadOnlyList<string> Values, Type? HeldType = null);
