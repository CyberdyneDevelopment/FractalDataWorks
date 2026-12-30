using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions.BuiltIns;

/// <summary>
/// IS_ROLEMEMBER(role): 1 for public, which every user belongs to, and 0 for any other role.
/// </summary>
[TypeOption(typeof(SqlScalarFunctions), "IsRoleMember", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class IsRoleMemberFunction : SqlScalarFunctionBase
{
    /// <summary>Initializes a new instance of the <see cref="IsRoleMemberFunction"/> class.</summary>
    public IsRoleMemberFunction()
        : base(name: "IsRoleMember", sqlName: "IS_ROLEMEMBER", fewestArguments: 1, mostArguments: 2)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<object?> Run(SqlFunctionCall call)
    {
        var role = call.Text(0);
        if (!role.HasSucceeded(out var roleValue))
            return role.PassUp<object?>();

        return SqlFunctionCall.Ok(string.Equals(roleValue, "public", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
    }
}
