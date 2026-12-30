using System;
using System.Globalization;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-4843: a code's category is its number divided by 10000, and the category chooses the HTTP status a caller is
/// answered. A declaration naming a role the catalogue does not hold is a configuration fault (500), not a downstream 502.
/// </summary>
public sealed class MessageCodeStatusTests
{
    private static int StatusOf(IGenericMessage message)
    {
        var code = message.Code.ShouldNotBeNull();
        return ResultCategories.ById(int.Parse(code[(code.AsSpan().LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture) / 10000).HttpStatus;
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ADeclaredRoleTheCatalogueLacksAnswersServerError()
        => StatusOf(AuthorizationLog<MessageCodeStatusTests>.RoleNameUnknown(NullLogger<MessageCodeStatusTests>.Instance, "Ghost")).ShouldBe(500);

    [Fact]
    [Trait("Priority", "P1")]
    public void AnAssignmentToARoleThatNoLongerExistsAnswersConflictNotServerError()
        => StatusOf(UserRolesHeldLog<MessageCodeStatusTests>.AssignedRoleMissing(NullLogger<MessageCodeStatusTests>.Instance, "0a1b2c3d-0000-0000-0000-00000000000a", "bbbbbbbb-0000-0000-0000-000000000001")).ShouldBe(409);
}
