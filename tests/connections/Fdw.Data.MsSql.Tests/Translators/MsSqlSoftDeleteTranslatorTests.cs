using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlSoftDeleteTranslatorTests
{
    private readonly MsSqlDeleteTranslator _sut = new();

    private static readonly TestContainers.Column[] Columns = TestContainers.Columns("Code", "Status", "IsDeleted", "DeletedAt");

    private static Microsoft.Data.SqlClient.SqlCommand Command(Fdw.Results.Result<Microsoft.Data.SqlClient.SqlCommand> result)
    {
        Assert.True(result.HasSucceeded(out var command));
        return Assert.IsType<Microsoft.Data.SqlClient.SqlCommand>(command);
    }

    private async Task<Fdw.Results.Result<Microsoft.Data.SqlClient.SqlCommand>> Run(SoftDeleteOptions options)
    {
        var container = TestContainers.Table("Customers", Columns);
        return await _sut.Translate(new DeleteCommand { SoftDelete = options }, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);
    }

    // The current row of one member that is not deleted, as a configuration delete selects it.
    private static FilterExpression MemberIsCurrent(string code) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = "Code", Operator = FilterOperators.ByName("Equal"), Value = code },
                new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
            ],
        },
    };

    [Fact]
    public async Task MarkerMatchesFlagsRatherThanDeletes()
    {
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.MarkerMatches)
        {
            DeletedAtColumn = "DeletedAt",
            Marker = new SoftDeleteMarker("Status", "gone"),
            FlagValue = true,
        };

        var result = await Run(options);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var sql = resultValue!.CommandText;
        sql.ShouldNotContain("DELETE FROM");
        sql.ShouldContain("UPDATE t SET t.[IsDeleted] = @fdw_sd_flag, t.[DeletedAt] = SYSDATETIMEOFFSET()");
        sql.ShouldContain("t.[Status] = @fdw_sd_marker");
        sql.ShouldContain("(t.[IsDeleted] IS NULL OR t.[IsDeleted] <> @fdw_sd_flag)");
        resultValue.Parameters["@fdw_sd_marker"].Value.ShouldBe("gone");
        resultValue.Parameters["@fdw_sd_flag"].Value.ShouldBe(true);
    }

    [Fact]
    public async Task FilterMatchesFlagsWithoutAMarkerOrAStagedSet()
    {
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { DeletedAtColumn = "DeletedAt", FlagValue = true };

        var result = await Run(options);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var sql = resultValue!.CommandText;
        sql.ShouldNotContain("DELETE FROM");
        sql.ShouldContain("UPDATE t SET t.[IsDeleted] = @fdw_sd_flag, t.[DeletedAt] = SYSDATETIMEOFFSET()");
        sql.ShouldNotContain("@fdw_sd_marker");
        sql.ShouldNotContain("OPENJSON");
        sql.ShouldContain("(t.[IsDeleted] IS NULL OR t.[IsDeleted] <> @fdw_sd_flag)");
    }

    [Fact]
    public async Task KeyMatchesForcesTheUpdateToSeek()
    {
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.KeyMatches) { DeletedAtColumn = "DeletedAt", FlagValue = true };

        var result = await Run(options);

        Assert.True(result.IsSuccess);
        Assert.Contains(" AS t WITH (FORCESEEK) WHERE ", Command(result).CommandText, System.StringComparison.Ordinal);
        Assert.Contains("(t.[IsDeleted] IS NULL OR t.[IsDeleted] <> @fdw_sd_flag)", Command(result).CommandText, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task KeyMatchesLeavesOnlyTheKeyOpenToTheSeek()
    {
        var command = new DeleteCommand
        {
            Filter = MemberIsCurrent("M1"),
            SoftDelete = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.KeyMatches) { FlagValue = true },
        };

        var result = await _sut.Translate(
            command, TestContainers.Table("Customers", TestContainers.Columns("Code", "IsCurrent", "IsDeleted")).Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var sql).ShouldBeTrue(result.CurrentMessage);
        sql!.CommandText.ShouldEndWith(
            " AS t WITH (FORCESEEK) WHERE [t].[Code] = @p0 AND CASE WHEN [t].[IsCurrent] = 1 AND [t].[IsDeleted] = 0 AND (t.[IsDeleted] IS NULL OR t.[IsDeleted] <> @fdw_sd_flag) THEN 1 ELSE 0 END = 1;");
        sql.Parameters["@p0"].Value.ShouldBe("M1");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task FilterMatchesKeepsTheFilterAsItIs()
    {
        var command = new DeleteCommand
        {
            Filter = MemberIsCurrent("M1"),
            SoftDelete = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { FlagValue = true },
        };

        var result = await _sut.Translate(
            command, TestContainers.Table("Customers", TestContainers.Columns("Code", "IsCurrent", "IsDeleted")).Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var sql).ShouldBeTrue(result.CurrentMessage);
        sql!.CommandText.ShouldEndWith(
            " AS t WHERE (([t].[Code] = @p0 AND [t].[IsCurrent] = 1 AND [t].[IsDeleted] = 0)) AND (t.[IsDeleted] IS NULL OR t.[IsDeleted] <> @fdw_sd_flag);");
    }

    [Fact]
    public async Task FilterMatchesLeavesThePlanToTheOptimizer()
    {
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { FlagValue = true };

        var result = await Run(options);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain("FORCESEEK", Command(result).CommandText, System.StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFalseFlagValueClosesTheRowsInsteadOfFlaggingThem()
    {
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { FlagValue = false };

        var result = await Run(options);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters["@fdw_sd_flag"].Value.ShouldBe(false);
        resultValue.CommandText.ShouldContain("(t.[IsDeleted] IS NULL OR t.[IsDeleted] <> @fdw_sd_flag)");
    }

    [Fact]
    public async Task AbsentFromSourceStagesTheKeysAndFlagsTheOthers()
    {
        var keys = new List<IReadOnlyDictionary<string, object?>>
        {
            new Dictionary<string, object?> { ["Code"] = "A" },
        };
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromSource)
        {
            AbsentFromSource = new AbsentKeySet(["Code"], keys),
            FlagValue = true,
        };

        var result = await Run(options);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var sql = resultValue!.CommandText;
        sql.ShouldContain("OPENJSON(@fdw_rows)");
        sql.ShouldContain("NOT EXISTS (SELECT 1 FROM #fdw_");
        sql.ShouldNotContain("DELETE FROM");
    }

    [Fact]
    public async Task MarkerModeWithASourceSetIsRefused()
    {
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.MarkerMatches)
        {
            Marker = new SoftDeleteMarker("Status", "gone"),
            AbsentFromSource = new AbsentKeySet(["Code"], new List<IReadOnlyDictionary<string, object?>>()),
            FlagValue = true,
        };

        var result = await Run(options);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22084");
    }

    [Fact]
    public async Task UnknownFlagColumnIsRefused()
    {
        var options = new SoftDeleteOptions("NoSuchFlag", SoftDeleteModes.MarkerMatches)
        {
            Marker = new SoftDeleteMarker("Status", "gone"),
            FlagValue = true,
        };

        var result = await Run(options);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22096");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("NoSuchFlag");
    }

    // FDW-6952: each reason SQL Server refuses a soft delete answers its own code; before, every reason was the text of MSSQL-21007.
    [Fact]
    public async Task AComputedSoftDeleteColumnAnswersItsOwnCode()
    {
        var container = TestContainers.Table(
            "Customers", new TestContainers.Column("Code"), new TestContainers.Column("IsDeleted"), new TestContainers.Column("DeletedAt", IsComputed: true));
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { DeletedAtColumn = "DeletedAt", FlagValue = true };

        var result = await _sut.Translate(new DeleteCommand { SoftDelete = options }, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22097");
    }

    [Fact]
    public async Task AnIdentityFlagColumnAnswersItsOwnCode()
    {
        var container = TestContainers.Table("Customers", new TestContainers.Column("Code"), new TestContainers.Column("IsDeleted", IsIdentity: true));
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { FlagValue = true };

        var result = await _sut.Translate(new DeleteCommand { SoftDelete = options }, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22098");
    }

    [Fact]
    public async Task AFlagColumnNameThatIsNotSafeToQuoteAnswersItsOwnCode()
    {
        var container = TestContainers.Table("Customers", TestContainers.Columns("Code", "Is Deleted"));
        var options = new SoftDeleteOptions("Is Deleted", SoftDeleteModes.FilterMatches) { FlagValue = true };

        var result = await _sut.Translate(new DeleteCommand { SoftDelete = options }, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22101");
    }

    [Fact]
    public async Task ASourceKeyRowWithNoValueForAKeyColumnAnswersTheRowStagingCode()
    {
        var keys = new List<IReadOnlyDictionary<string, object?>> { new Dictionary<string, object?> { ["Status"] = "A" } };
        var options = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromSource)
        {
            AbsentFromSource = new AbsentKeySet(["Code"], keys),
            FlagValue = true,
        };

        var result = await Run(options);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("MSSQL-21040");
    }

    [Fact]
    public async Task DeleteWithoutSoftDeleteOrFilterIsRefusedUnlessItAsksForEveryRow()
    {
        var container = TestContainers.Table("Customers", Columns);

        var refused = await _sut.Translate(new DeleteCommand(), container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);
        var result = await _sut.Translate(new DeleteCommand { AllRows = true }, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        refused.HasSucceeded(out _).ShouldBeFalse();
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldStartWith("DELETE FROM");
        resultValue.CommandText.ShouldNotContain("WHERE");
    }

    [Fact]
    public async Task ASoftDeleteWithNoFilterIsNotRefused()
    {
        // FDW-3660 refuses a delete that states no rows; a soft delete's own options bound the rows it flags.
        var container = TestContainers.Table("Customers", Columns);
        var command = new DeleteCommand { SoftDelete = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { FlagValue = true } };

        var result = await _sut.Translate(command, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.CurrentMessage?.ShouldNotContain("AllRows()");
    }
}
