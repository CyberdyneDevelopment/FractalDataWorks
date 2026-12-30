using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A read of a data set is judged for its reader at every source, as a read of the source's container is (FDW-11100). Each kind is read through both gateways.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class DataSetReadsThroughAGatewayTests
{
    private const string DataSet = "People";

    /// <summary>Gets every kind that opens its own sources, through each gateway.</summary>
    public static TheoryData<string, bool> Kinds => Both("Simple", "Compound Join", "Compound Union", "Federated Join", "Federated Union");

    /// <summary>Gets the kinds that return a privileged column a field is mapped to, through each gateway.</summary>
    public static TheoryData<string, bool> KindsThatReturnAMappedColumn => Both("Compound Join", "Compound Union");

    /// <summary>Gets the kinds that read a source without a projection, through each gateway.</summary>
    public static TheoryData<string, bool> KindsThatLeavePrivilegedColumnsOut => Both("Simple", "Federated Join", "Federated Union");

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ASourceTheReaderMayNotReadRefusesTheReadBeforeAConnection(string kind, bool etl)
    {
        var company = await GuardedCompany.Build();

        var read = await Read(company, etl, ContainerReadsTests.Caller(permissions: ["datasets:read"]), Over(kind, "Payroll", "Salary"));

        read.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101000");
        ReachedClosed(company, kind);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AReaderWithThePermissionOfTheContainerReadsTheDataSet(string kind, bool etl)
    {
        var company = await GuardedCompany.Build();

        var read = await Read(company, etl, ContainerReadsTests.Caller(permissions: ["datasets:read", GuardedCompany.PayrollPermission]), Over(kind, "Payroll", "Salary"));

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        company.Reached.ShouldBeGreaterThan(0);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ThePlatformItselfReadsTheDataSet(string kind, bool etl)
    {
        var company = await GuardedCompany.Build();

        var read = await Read(company, etl, ContainerReadsTests.Caller(isSystem: true), Over(kind, "Payroll", "Salary"));

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        company.Reached.ShouldBeGreaterThan(0);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task APolicyThatDoesNotAdmitTheReaderRefusesTheRead(string kind, bool etl)
    {
        var company = await GuardedCompany.Build("DenyAll");

        var read = await Read(company, etl, ContainerReadsTests.Caller(permissions: ["datasets:read", GuardedCompany.PayrollPermission]), Over(kind, "Invoices", "TaxNumber"));

        read.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("CONTAINERREAD-101031");
        company.Reached.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ADataSetOverOpenContainersIsReadByAnyone(string kind, bool etl)
    {
        var company = await GuardedCompany.Build();

        var read = await Read(company, etl, ContainerReadsTests.Caller(), Over(kind, "Invoices", "TaxNumber"));

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        company.Reached.ShouldBeGreaterThan(0);
    }

    [Theory]
    [MemberData(nameof(KindsThatReturnAMappedColumn))]
    public async Task APrivilegedColumnTheDataSetReturnsAsksForTheRight(string kind, bool etl)
    {
        var refusing = await GuardedCompany.Build();
        (await Read(refusing, etl, ContainerReadsTests.Caller(permissions: ["datasets:read"]), Over(kind, "Staff", "TaxNumber")))
            .FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101030");
        refusing.Reached.ShouldBe(0);

        var admitting = await GuardedCompany.Build();
        var admitted = await Read(admitting, etl, ContainerReadsTests.Caller(permissions: [GuardedCompany.PrivilegedPermission]), Over(kind, "Staff", "TaxNumber"));
        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
    }

    [Theory]
    [MemberData(nameof(KindsThatLeavePrivilegedColumnsOut))]
    public async Task APrivilegedColumnTheDataSetDoesNotReturnRefusesNobody(string kind, bool etl)
    {
        var company = await GuardedCompany.Build();

        var read = await Read(company, etl, ContainerReadsTests.Caller(), Over(kind, "Staff", "Name"));

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReadThatGroupsByAPrivilegedColumnAsksForTheRight(bool etl)
    {
        var company = await GuardedCompany.Build();
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Aggregation = new AggregationExpression { GroupByFields = ["Value"], Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { ["Rows"] = "COUNT(*)" } },
        };

        var read = await Read(company, etl, ContainerReadsTests.Caller(permissions: ["datasets:read"]), Over("Simple", "Staff", "TaxNumber"), query);

        read.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101030");
        company.Reached.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APageIsJudgedAsTheWholeIs(bool etl)
    {
        var company = await GuardedCompany.Build();
        var page = new QueryCommand<Dictionary<string, object?>> { Paging = new PagingExpression { Skip = 0, Take = 10 } };

        var read = await Read(company, etl, ContainerReadsTests.Caller(permissions: ["datasets:read"]), Over("Simple", "Payroll", "Salary"), page);

        read.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101000");
        company.Reached.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStreamIsJudgedAsAReadIs(bool etl)
    {
        var company = await GuardedCompany.Build();
        var gateway = await company.Gateway(etl, ContainerReadsTests.Caller(permissions: ["datasets:read"]), Over("Simple", "Payroll", "Salary"));

        var opened = await gateway.OpenRecordSource(new QueryCommand<Dictionary<string, object?>>(), new DataSetTarget(DataSet), TestContext.Current.CancellationToken);

        opened.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101000");
        company.Reached.ShouldBe(0);
    }

    // The source is asked for every column, to filter on; only the columns that are returned are judged.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASourceThatDoesNotFilterIsReadWithoutItsPrivilegedColumns(bool etl)
    {
        var company = await GuardedCompany.Build();
        var staff = GuardedCompany.Source("Staff", 1, ("Person", "Name"), ("Tax", "TaxNumber"));
        staff.SupportsPredicatePushdown = false;
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = new FilterCondition { PropertyName = "Person", Operator = FilterOperators.ByName("Equal"), Value = "1" } },
        };

        var read = await Read(company, etl, ContainerReadsTests.Caller(), Simple(staff, "Person", "Tax"), query);

        read.HasSucceeded(out var rows).ShouldBeTrue(read.CurrentMessage);
        var row = rows.ShouldNotBeNull().ShouldHaveSingleItem();
        row["Person"].ShouldBe("1");
        row.Keys.ShouldNotContain("Tax");
        row.Keys.ShouldNotContain("TaxNumber");
    }

    // Two paths of a store may hold one name: the container of the stated path is the one that is judged.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStackedContainerOfTheSameNameInAClosedPathRefusesTheRead(bool etl)
    {
        var company = await GuardedCompany.Build();
        var archived = GuardedCompany.Source("Orders", 2, ("Value", "Amount"));
        archived.Name = archived.SourceName = "Archived";
        archived.PathValue = GuardedCompany.Archive;
        var stacked = Compound("Union", [GuardedCompany.Source("Orders", 1, ("Value", "Amount")), archived], [], "Value");

        (await Read(company, etl, ContainerReadsTests.Caller(permissions: ["datasets:read"]), stacked))
            .FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101000");
        company.Reached.ShouldBe(0);

        var admitted = await Read(company, etl, ContainerReadsTests.Caller(permissions: [GuardedCompany.PayrollPermission]), stacked);
        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AJoinToAnOpenContainerIsNotRefusedForAClosedOneOfItsName(bool etl)
    {
        var company = await GuardedCompany.Build();
        var joined = Compound(
            "Join",
            [GuardedCompany.Source("Invoices", 1, ("Number", "Id")), GuardedCompany.Source("Orders", 2, ("Key", "Id"), ("Value", "Amount"))],
            [new DataSetJoinConfiguration
            {
                LeftSourceName = "Invoices",
                RightSourceName = "Orders",
                JoinType = "Inner",
                Ordinal = 1,
                Columns = [new DataSetJoinColumnConfiguration { Ordinal = 1, LeftFieldName = "Number", RightFieldName = "Key" }],
            }],
            "Number", "Value");

        var read = await Read(company, etl, ContainerReadsTests.Caller(), joined);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        company.Reached.ShouldBe(1);
    }

    private static TheoryData<string, bool> Both(params string[] kinds)
    {
        var data = new TheoryData<string, bool>();
        foreach (var kind in kinds)
        {
            data.Add(kind, false);
            data.Add(kind, true);
        }

        return data;
    }

    // A Federated data set reads its sources one after another, so an open source may be read before the closed one refuses the read.
    private static void ReachedClosed(GuardedCompany company, string kind)
        => company.Reached.ShouldBeLessThanOrEqualTo(kind.StartsWith("Federated", StringComparison.Ordinal) ? 1 : 0);

    private static async Task<Result<IEnumerable<Dictionary<string, object?>>>> Read(
        GuardedCompany company, bool etl, IAuthenticationContext caller, IDataSetImplementationConfiguration dataSet, QueryCommand<Dictionary<string, object?>>? query = null)
        => await (await company.Gateway(etl, caller, dataSet)).Execute<IEnumerable<Dictionary<string, object?>>>(
            query ?? new QueryCommand<Dictionary<string, object?>>(), new DataSetTarget(DataSet), TestContext.Current.CancellationToken);

    // A data set of the kind whose field Value comes from the column; a joined or stacked one has the open container Orders as its first source.
    private static IDataSetImplementationConfiguration Over(string kind, string container, string column)
        => kind switch
        {
            "Simple" => Simple(GuardedCompany.Source(container, 1, ("Value", column)), "Value"),
            "Compound Join" => Compound("Join", Joined(container, column), [Join(container)], "Number", "Value"),
            "Compound Union" => Compound("Union", Stacked(container, column), [], "Value"),
            "Federated Join" => Federated("Join", Joined(container, column), [Join(container)], "Number", "Value"),
            _ => Federated("Union", Stacked(container, column), [], "Value"),
        };

    private static List<DataSetSourceConfiguration> Joined(string container, string column)
        => [GuardedCompany.Source("Orders", 1, ("Number", "Id")), GuardedCompany.Source(container, 2, ("Key", "Id"), ("Value", column))];

    private static List<DataSetSourceConfiguration> Stacked(string container, string column)
        => [GuardedCompany.Source("Orders", 1, ("Value", "Amount")), GuardedCompany.Source(container, 2, ("Value", column))];

    private static DataSetJoinConfiguration Join(string container) => new()
    {
        LeftSourceName = "Orders",
        RightSourceName = container,
        JoinType = "Inner",
        Ordinal = 1,
        Columns = [new DataSetJoinColumnConfiguration { Ordinal = 1, LeftFieldName = "Number", RightFieldName = "Key" }],
    };

    private static List<DataSetFieldConfiguration> Fields(string[] names)
        => [.. names.Select((name, ordinal) => new DataSetFieldConfiguration { Name = name, Ordinal = ordinal, IsKey = ordinal == 0 })];

    private static SimpleDataSetConfiguration Simple(DataSetSourceConfiguration source, params string[] fields)
        => new() { Name = DataSet, Implementation = "Simple", Fields = Fields(fields), Sources = [source] };

    private static CompoundDataSetConfiguration Compound(
        string combination, List<DataSetSourceConfiguration> sources, List<DataSetJoinConfiguration> joins, params string[] fields)
        => new() { Name = DataSet, Implementation = "Compound", Fields = Fields(fields), Sources = sources, SourceCombination = combination, Joins = joins };

    private static FederatedDataSetConfiguration Federated(
        string combination, List<DataSetSourceConfiguration> sources, List<DataSetJoinConfiguration> joins, params string[] fields)
        => new() { Name = DataSet, Implementation = "Federated", Fields = Fields(fields), Sources = sources, SourceCombination = combination, Joins = joins };
}
