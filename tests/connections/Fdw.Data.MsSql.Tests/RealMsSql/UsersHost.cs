using System;
using System.Threading.Tasks;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// One host of the real-SQL user tests: its own users provider and gateway over the throwaway users database of a <see cref="UsersDatabaseFixture"/>,
/// so two hosts meet each other's locks as two servers of one database do.
/// </summary>
/// <param name="Users">The users provider of this host.</param>
/// <param name="Gateway">The gateway this host's provider writes through.</param>
internal sealed record UsersHost(UserConfigurationProvider Users, SqlServerConfigurationGateway Gateway)
{
    /// <summary>The tenant a seeded user's audience names.</summary>
    internal static readonly Guid Larosai = Guid.Parse("81000000-0000-0000-0000-000000000001");

    /// <summary>The tenant a seeded user belongs to.</summary>
    internal static readonly Guid Cyberdyne = Guid.Parse("81000000-0000-0000-0000-000000000002");

    /// <summary>Makes a host of the fixture's database, or skips the calling test visibly when no SQL Server was configured.</summary>
    /// <param name="fixture">The users database the host works on.</param>
    /// <returns>The host.</returns>
    internal static async Task<UsersHost> Create(UsersDatabaseFixture fixture)
    {
        fixture.RequireDatabase();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open);
        var users = new UserConfigurationProvider(
            NullLogger<UserConfigurationProvider>.Instance, gateway, UsersDatabaseFixture.StoreName, UsersDatabaseFixture.Schema, "Users");
        users.Register("Users", new UserImplementationConfigurationProvider(
            NullLogger<UserImplementationConfigurationProvider>.Instance,
            gateway,
            UsersDatabaseFixture.StoreName,
            UsersDatabaseFixture.Schema,
            "UsersConfiguration"));
        return new UsersHost(users, gateway);
    }

    /// <summary>Creates a user through this host.</summary>
    /// <returns>The new user's id.</returns>
    internal async Task<Guid> Seed()
    {
        var id = Guid.CreateVersion7();
        var name = $"dana-{id:N}";
        var seeded = await Users.Create(
            new UserImplementationConfiguration
            {
                Id = id,
                Username = name,
                Email = "old@example.test",
                IsActive = true,
                IsCurrent = true,
                CreatedAt = DateTimeOffset.UtcNow,
                TenantId = Cyberdyne,
                Salt = "first-salt",
                AlgorithmName = "Pbkdf2",
                AudienceTenantId = Larosai,
            },
            "Users",
            "Users",
            name,
            TestContext.Current.CancellationToken);
        seeded.IsSuccess.ShouldBeTrue(seeded.CurrentMessage);
        return id;
    }
}
