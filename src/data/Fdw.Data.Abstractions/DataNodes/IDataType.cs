using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Abstract type domain that normalizes storage-native types across different backends.
/// </summary>
/// <remarks>
/// Each storage backend maps its native types (e.g., SQL Server <c>bigint</c>,
/// PostgreSQL <c>int8</c>) to a shared abstract type (e.g., <c>Int64</c>) so that
/// DataSet field definitions remain portable across connection types.
/// <para>
/// Extends <see cref="ITypeOption{TKey,TBase}"/> so all abstract types are enumerable
/// via the <see cref="DataTypes"/> TypeCollection.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IDataType : ITypeOption<int, DataTypeBase>
{
    /// <summary>
    /// Gets the canonical name of this abstract type (e.g., "Int64", "String", "Decimal").
    /// </summary>
    new string Name { get; }

    /// <summary>Gets the CLR type of the values this type reads: what <see cref="Convert"/> hands back.</summary>
    Type ClrType { get; }

    /// <summary>
    /// Gets the fully qualified name of <see cref="ClrType"/>, such as <c>System.Int32</c>: where the type comes from.
    /// </summary>
    /// <remarks>
    /// A field states its type by <see cref="Name"/> and nothing stores this value. It is here for a reader that
    /// wants to know which .NET type a name stands for.
    /// </remarks>
    string FullName { get; }

    /// <summary>
    /// Gets whether a value of this type has a text form that can be placed in an expression (a filter's <c>{{name}}</c>
    /// reference). Binary does not.
    /// </summary>
    bool RendersInExpressions { get; }

    /// <summary>
    /// Gets whether a value of this type is written bare (unquoted) in a record condition, so the condition compares it as what it is (a number, a
    /// true or false) and not as text (FDW-8657). Every option states it.
    /// </summary>
    bool IsWrittenBare { get; }

    /// <summary>
    /// Converts a value to this type's CLR value: text is parsed with the invariant culture, and a value already of this type's <see cref="ClrType"/> is kept as it is.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>
    /// The value as <see cref="ClrType"/>, or a failure when it is not a value of this type. A value that does not convert
    /// is refused; no value is ever invented for it.
    /// </returns>
    Result<object> Convert(object? value, ILogger logger);

    /// <summary>
    /// Says whether a value is one of this type, as <see cref="Convert"/> reads it, without building a failure: for a caller that asks and logs
    /// its own refusal, so the answer no is no log line.
    /// </summary>
    /// <param name="value">The value to read.</param>
    /// <returns>True when <see cref="Convert"/> would read the value.</returns>
    bool Reads(object? value);

    /// <summary>Says whether a value is one of this type, and gives the value as <see cref="ClrType"/> when it is; no failure is built.</summary>
    /// <param name="value">The value to read.</param>
    /// <param name="read">The value as <see cref="ClrType"/> when it is one of this type; otherwise null.</param>
    /// <returns>True when the value was read.</returns>
    bool Reads(object? value, [NotNullWhen(true)] out object? read);

    /// <summary>Writes a value of this type as invariant text, the form that <see cref="Convert"/> reads back.</summary>
    /// <param name="value">A value of this type's <see cref="ClrType"/>.</param>
    /// <returns>The text.</returns>
    string Format(object value);
}
