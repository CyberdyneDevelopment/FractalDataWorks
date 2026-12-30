using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Schema;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.PrivilegedColumns;

/// <summary>
/// A read of a data store that returns a privileged column asks for the right to it in whatever way it returns the column: grouped, measured, joined, stacked
/// or inside a unit of work (FDW-11100). A column is privileged by the container it comes from.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class PrivilegedReadsOfEveryShapeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatGroupsByThePrivilegedColumn(bool etl)
        => AsksForTheRight(etl, "Staff", Grouped("TaxNumber", "COUNT(*)"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatMeasuresThePrivilegedColumn(bool etl)
        => AsksForTheRight(etl, "Staff", Grouped("Name", "MAX(TaxNumber)"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatJoinsThePrivilegedColumn(bool etl)
        => AsksForTheRight(etl, "Orders", Joining("Staff", new ProjectionField { PropertyName = "TaxNumber", SourceContainer = "Staff" }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatJoinsThePrivilegedColumnWithoutItsContainer(bool etl)
        => AsksForTheRight(etl, "Orders", Joining("Staff", new ProjectionField { PropertyName = "TaxNumber" }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatStacksThePrivilegedColumn(bool etl)
        => AsksForTheRight(etl, "Orders", new QueryCommand<Dictionary<string, object?>>
        {
            Projection = new ProjectionExpression { Fields = [new ProjectionField { PropertyName = "Amount", Alias = "Value" }] },
            Unions = [new UnionBranch { ContainerName = "Staff", Fields = [new ProjectionField { PropertyName = "TaxNumber", Alias = "Value" }] }],
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatGroupsByAnotherColumn(bool etl)
        => IsReadByAnyone(etl, "Staff", Grouped("Name", "COUNT(*)"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AReadThatJoinsANormalColumnToAContainerWithAPrivilegedOneOfThatName(bool etl)
        => IsReadByAnyone(etl, "Staff", Joining("Invoices", new ProjectionField { PropertyName = "TaxNumber", SourceContainer = "Invoices" }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReadInAUnitOfWork(bool etl)
    {
        var query = new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Privileged) };

        var refusing = await GuardedCompany.Build();
        (await ReadInAUnit(refusing, etl, query)).FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101030");
        refusing.Reached.ShouldBe(0);

        var admitting = await GuardedCompany.Build();
        var admitted = await ReadInAUnit(admitting, etl, query, GuardedCompany.PrivilegedPermission);
        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
        admitting.Reached.ShouldBe(1);
    }

    private static QueryCommand<Dictionary<string, object?>> Grouped(string by, string measure) => new()
    {
        Aggregation = new AggregationExpression
        {
            GroupByFields = [by],
            Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { ["Measured"] = measure },
        },
    };

    private static QueryCommand<Dictionary<string, object?>> Joining(string container, ProjectionField field) => new()
    {
        Joins = [new JoinExpression { TargetContainerName = container, JoinType = "Inner", JoinConditions = [("Id", "Id")] }],
        Projection = new ProjectionExpression { Fields = [field] },
    };

    private static async Task AsksForTheRight(bool etl, string container, QueryCommand<Dictionary<string, object?>> query)
    {
        var refusing = await GuardedCompany.Build();
        (await Read(refusing, etl, container, query)).FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101030");
        refusing.Reached.ShouldBe(0);

        await Reads(etl, container, query, GuardedCompany.PrivilegedPermission);
    }

    private static Task IsReadByAnyone(bool etl, string container, QueryCommand<Dictionary<string, object?>> query) => Reads(etl, container, query);

    private static async Task Reads(bool etl, string container, QueryCommand<Dictionary<string, object?>> query, params string[] permissions)
    {
        var company = await GuardedCompany.Build();
        var read = await Read(company, etl, container, query, permissions);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        company.Reached.ShouldBe(1);
    }

    private static async Task<Result<IEnumerable<Dictionary<string, object?>>>> Read(
        GuardedCompany company, bool etl, string container, QueryCommand<Dictionary<string, object?>> query, params string[] permissions)
        => await (await company.Gateway(etl, ContainerReadsTests.Caller(permissions: permissions))).Execute<IEnumerable<Dictionary<string, object?>>>(
            query, GuardedCompany.Target(container), TestContext.Current.CancellationToken);

    private static async Task<Result<IEnumerable<Dictionary<string, object?>>>> ReadInAUnit(
        GuardedCompany company, bool etl, QueryCommand<Dictionary<string, object?>> query, params string[] permissions)
    {
        var gateway = await company.Gateway(etl, ContainerReadsTests.Caller(permissions: permissions));
        var opened = await gateway.BeginTransaction(GuardedCompany.Store, TestContext.Current.CancellationToken);
        opened.HasSucceeded(out var transaction).ShouldBeTrue(opened.CurrentMessage);
        await using var unit = transaction.ShouldNotBeNull();
        return await unit.Execute<IEnumerable<Dictionary<string, object?>>>(query, GuardedCompany.Target("Staff"), TestContext.Current.CancellationToken);
    }
}
