using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.Builders.Results;

/// <summary>
/// The field's type was declared from a .NET type that more than one data type reads (FDW-7938).
/// </summary>
[TypeOption(typeof(BuilderResultCodes), "FieldTypeReadByManyDataTypes", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class FieldTypeReadByManyDataTypesCode : BuilderResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FieldTypeReadByManyDataTypesCode"/> class.
    /// </summary>
    public FieldTypeReadByManyDataTypesCode()
        : base(21035, "FieldTypeReadByManyDataTypes",
            ResultSeverities.ByName("Error"),
            "{Type} is read by more than one data type ({DataTypes}); state the field's data type by its DataTypes option",
            isRetryable: false)
    {
    }
}
