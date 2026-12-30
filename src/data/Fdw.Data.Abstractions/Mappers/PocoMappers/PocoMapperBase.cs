using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.Abstractions.Mappers.PocoMappers;

/// <summary>
/// Base class for POCO mappers.
/// Provides default implementation structure for reflection-free mapping.
/// Key is the fully-qualified type name for lookup.
/// </summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(60000, 69999)]
[ReturnsResultCodeRange(90000, 99999)]
public abstract class PocoMapperBase : TypeOptionBase<string, PocoMapperBase>, IPocoMapper
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PocoMapperBase"/> class.
    /// </summary>
    /// <param name="typeFullName">The fully-qualified type name used as the lookup key.</param>
    /// <param name="targetType">The target .NET type this mapper creates.</param>
    protected PocoMapperBase(string typeFullName, Type targetType)
        : base(typeFullName, targetType.Name)
    {
        TargetType = targetType;
        PocoMapperBaseLog<PocoMapperBase>.MapperRegistering(NullLogger<PocoMapperBase>.Instance, typeFullName, targetType.Name);
    }

    /// <inheritdoc/>
    public Type TargetType { get; }

    /// <inheritdoc/>
    public abstract Result<object> MapFromReader(DbDataReader reader, IStorageContainer container, ILogger logger);

    /// <inheritdoc/>
    public abstract Result<object> MapFromDictionary(IDictionary<string, object?> data, ILogger logger);

    /// <inheritdoc/>
    public abstract IReadOnlyList<string> GetPropertyNames();

    /// <inheritdoc/>
    public abstract IReadOnlyDictionary<string, object?> MapToParameters(object instance);

    /// <inheritdoc/>
    public abstract Result SetValue(object instance, string columnName, object? value);

    /// <inheritdoc/>
    public abstract IReadOnlyList<string> InitOnlyPropertyNames { get; }

    /// <summary>The failure a generated <see cref="SetValue"/> answers for a mapped property that is init-only (FDW-8590).</summary>
    /// <param name="columnName">The mapped column (property) name that cannot be set.</param>
    /// <returns>The failure naming this mapper's type and the column.</returns>
    protected Result NotSettable(string columnName)
        => Failure.From(PocoMapperBaseLog<PocoMapperBase>.PropertyNotSettable(NullLogger<PocoMapperBase>.Instance, TargetType.Name, columnName));

    /// <inheritdoc/>
    public abstract IList CreateList();

    /// <inheritdoc/>
    public abstract Array CreateArray(int length);

    /// <inheritdoc/>
    public abstract IGenericConfiguration? GetTypedBody(object parent);

    /// <inheritdoc/>
    public abstract void SetTypedBody(object parent, IGenericConfiguration? body);

    /// <inheritdoc/>
    public abstract IReadOnlyList<IChildCascadeDescriptor> CascadeChildren { get; }
}
