using System.Collections.Generic;
using System.Threading.Tasks;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// A users database with ConfigurationDb's options as a server without optimized locking has them (SQL Server Express, or any server before
/// 2025), where FDW-9487's deadlocks were seen: <c>READ_COMMITTED_SNAPSHOT</c> on, accelerated database recovery off and optimized locking off.
/// The fixture states each option itself, so a test on it runs on those options whatever the server's own defaults are.
/// </summary>
public sealed class ConfigurationDbOptionsUsersDatabaseFixture : UsersDatabaseFixture
{
    // Optimized locking exists from SQL Server 2025 (major version 17), and needs accelerated recovery, so it is turned off first.
    // A server before 2025 has no optimized locking to turn off.
    /// <inheritdoc />
    protected override IReadOnlyList<string> DatabaseOptions(string database)
        =>
        [
            $"IF CAST(SERVERPROPERTY('ProductMajorVersion') AS int) >= 17 EXEC(N'ALTER DATABASE [{database}] SET OPTIMIZED_LOCKING = OFF')",
            $"ALTER DATABASE [{database}] SET ACCELERATED_DATABASE_RECOVERY = OFF",
            $"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE",
            $"ALTER DATABASE [{database}] SET ALLOW_SNAPSHOT_ISOLATION OFF",
        ];

    /// <summary>Reads the three options back from the database and fails the calling test when one is not as stated.</summary>
    /// <returns>A line that says the options, for the test's output.</returns>
    public async Task<string> RequireStatedOptions()
    {
        var options = (await Rows(
            "SELECT CAST(is_read_committed_snapshot_on AS int) AS Rcsi, CAST(is_accelerated_database_recovery_on AS int) AS Adr, "
            + "CAST(DATABASEPROPERTYEX(name, 'IsOptimizedLockingOn') AS int) AS OptimizedLocking, @@VERSION AS Server "
            + "FROM sys.databases WHERE name = DB_NAME()")).ShouldHaveSingleItem();

        ((int)options["Rcsi"]!).ShouldBe(1);
        ((int)options["Adr"]!).ShouldBe(0);
        // NULL: the server has no optimized locking (before 2025).
        if (options["OptimizedLocking"] is not null)
            ((int)options["OptimizedLocking"]!).ShouldBe(0);

        return $"RCSI 1, ADR 0, OL {(options["OptimizedLocking"] is null ? "absent" : "0")} on {((string)options["Server"]!).Split('\n')[0].Trim()}";
    }
}
