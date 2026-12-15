using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// The mapper of <see cref="TestUncopiedConfig"/> (FDW-8366), written by hand because a generated one copies its own records. Its copy fails
/// the way a generated mapper's does, or is a record of another type, as the record says.
/// </summary>
[TypeOption(typeof(PocoMapperCollection), "TestUncopiedConfig")]
public sealed class TestUncopiedConfigMapper : PocoMapperBase
{
    /// <summary>Initializes a new instance of the <see cref="TestUncopiedConfigMapper"/> class.</summary>
    public TestUncopiedConfigMapper()
        : base(typeof(TestUncopiedConfig).FullName!, typeof(TestUncopiedConfig))
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<IChildCascadeDescriptor> CascadeChildren => [];

    /// <inheritdoc/>
    public override IGenericResult<object> MapFromReader(DbDataReader reader, IStorageContainer container, ILogger logger) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override IGenericResult<object> MapFromDictionary(IDictionary<string, object?> data, ILogger logger)
        => data[nameof(TestUncopiedConfig.CopyFails)] is true
            ? GenericResult<object>.Failure(
                MapperResultCodes.MappingFailed,
                ResultDetails.Create("Type", nameof(TestUncopiedConfig), "Source", "dictionary", "Error", "this record cannot be copied"))
            : GenericResult<object>.Success(new object());

    /// <inheritdoc/>
    public override IReadOnlyList<string> GetPropertyNames() => [nameof(TestUncopiedConfig.CopyFails)];

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object?> MapToParameters(object instance)
        => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(TestUncopiedConfig.CopyFails)] = ((TestUncopiedConfig)instance).CopyFails,
        };

    /// <inheritdoc/>
    public override IReadOnlyList<string> InitOnlyPropertyNames => [];

    /// <inheritdoc/>
    public override IGenericResult SetValue(object instance, string columnName, object? value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override IList CreateList() => new List<TestUncopiedConfig>();

    /// <inheritdoc/>
    public override Array CreateArray(int length) => new TestUncopiedConfig[length];

    /// <inheritdoc/>
    public override IGenericConfiguration? GetTypedBody(object parent) => null;

    /// <inheritdoc/>
    public override void SetTypedBody(object parent, IGenericConfiguration? body) => throw new NotSupportedException();
}
