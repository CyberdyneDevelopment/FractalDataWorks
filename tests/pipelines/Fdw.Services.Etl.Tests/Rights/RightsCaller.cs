using System;
using Fdw.Services.Authentication.Abstractions.Security;
using Moq;

namespace Fdw.Services.Etl.Tests.Rights;

/// <summary>The caller of a rights test, held by the test so that it stays for the whole of it.</summary>
internal sealed class RightsCaller : IAuthenticationContextAccessor
{
    public static readonly Guid Tenant = Guid.Parse("11040000-0000-0000-0000-0000000000e1");

    public static readonly Guid Person = Guid.Parse("11040000-0000-0000-0000-0000000000e2");

    public RightsCaller()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.UserId).Returns(Person.ToString("D"));
        caller.SetupGet(c => c.Roles).Returns([]);
        caller.SetupGet(c => c.Permissions).Returns([]);
        Current = caller.Object;
    }

    public IAuthenticationContext? Current { get; set; }
}
