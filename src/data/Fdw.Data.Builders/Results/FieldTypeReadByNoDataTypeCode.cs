using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// The field's type was declared from a .NET type that no data type reads (FDW-7938).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "FieldTypeReadByNoDataType", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class FieldTypeReadByNoDataTypeCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FieldTypeReadByNoDataTypeCode"/> class.
    /// </summary>
    public FieldTypeReadByNoDataTypeCode()
        : base(21034, "FieldTypeReadByNoDataType",
            ResultSeverities.ByName("Error"),
            "No data type reads values of {Type}; state the field's data type by its DataTypes option",
            isRetryable: false)
    {
    }
}
