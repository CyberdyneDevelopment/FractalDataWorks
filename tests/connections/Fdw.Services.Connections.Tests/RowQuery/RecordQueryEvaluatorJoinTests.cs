using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Connections.RowQuery;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests.RowQuery;

/// <summary>
/// A source that cannot join answers an inner join on several column pairs in memory (FDW-6809): a row is kept only when one row of the
/// joined container matches it on every pair, and a missing value matches nothing.
/// </summary>
public sealed class RecordQueryEvaluatorJoinTests
{
    private static readonly IDataContainer Orders =
        ContainerStub.Build("orders", ("id", false), ("customer", true), ("region", true), ("year", true));

    private static readonly IDataContainer Customers =
        ContainerStub.Build("customers", ("code", false), ("home_region", true), ("joined_year", true));

    private static Dictionary<string, object?> Order(string id, int? customer, string? region, int? year) =>
        new(StringComparer.Ordinal) { ["id"] = id, ["customer"] = customer, ["region"] = region, ["year"] = year };

    private static Dictionary<string, object?> Customer(int code, string? region, int? year) =>
        new(StringComparer.Ordinal) { ["code"] = code, ["home_region"] = region, ["joined_year"] = year };

    private static async Task<IReadOnlyList<object?>> Kept(params (string LeftField, string RightField)[] conditions)
    {
        // Order A matches customer 1 on all three columns; B shares only the code; C shares the code and the region; D states no region.
        var orders = new[] { Order("A", 1, "north", 2020), Order("B", 1, "south", 2020), Order("C", 1, "north", 2021), Order("D", 2, null, 2020) };
        IReadOnlyList<IReadOnlyDictionary<string, object?>> customers = [Customer(1, "north", 2020), Customer(2, null, 2020)];

        var result = await RecordQueryEvaluator.Evaluate(
            orders, Orders, filter: null,
            joins: [new JoinExpression { TargetContainerName = "customers", JoinType = "INNER", JoinConditions = conditions }],
            loadJoinedRows: (_, _) => Task.FromResult<Result<JoinedRowsResult>>(Result<JoinedRowsResult>.Succeeded(new JoinedRowsResult(Customers, customers))),
            joinPolicy: NeverAsked(), logger: NullLogger<RecordQueryEvaluatorJoinTests>.Instance,
            cancellationToken: TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        return [.. resultValue!.Select(row => row["id"])];
    }

    // FDW-10361: no time zone is assumed over a file's rows either, in a filter or in a join key.
    private static async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>> Read(
        object sold, IFilterExpression? filter, object? joinedDay = null)
    {
        var orders = ContainerStub.Build("orders", ("id", false), ("sold", true));
        var days = ContainerStub.Build("days", ("day", true));
        IReadOnlyList<IReadOnlyDictionary<string, object?>> dayRows = [new Dictionary<string, object?>(StringComparer.Ordinal) { ["day"] = joinedDay }];
        return await RecordQueryEvaluator.Evaluate(
            [new Dictionary<string, object?>(StringComparer.Ordinal) { ["id"] = "A", ["sold"] = sold }], orders, filter,
            joins: joinedDay is null ? [] : [new JoinExpression { TargetContainerName = "days", JoinType = "INNER", JoinConditions = [("sold", "day")] }],
            loadJoinedRows: (_, _) => Task.FromResult<Result<JoinedRowsResult>>(Result<JoinedRowsResult>.Succeeded(new JoinedRowsResult(days, dayRows))),
            joinPolicy: NeverAsked(), logger: NullLogger<RecordQueryEvaluatorJoinTests>.Instance,
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [Trait("Category", "RowQuery")]
    [InlineData("Equal")]
    [InlineData("In")]
    public async Task AFilterOverADateWithAnOffsetAndOneWithoutIsRefused(string op)
    {
        var filter = new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "sold", Operator = FilterOperators.ByName(op), Value = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) },
        };

        var result = await Read(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), filter);

        result.FailureResultCode().ShouldBe(21005, "DateOffsetsDiffer");
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public async Task AFilterMatchesADateWithoutAnOffsetAsWritten()
    {
        var filter = new FilterExpression { Root = new FilterCondition { PropertyName = "sold", Operator = FilterOperators.ByName("Equal"), Value = "2026-01-01" } };

        var result = await Read(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), filter);

        result.ShouldHaveSucceeded()!.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    public async Task AJoinOnADateWithAnOffsetAndOneWithoutIsRefusedAndOnTwoOfAKindJoins()
    {
        var written = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

        var mixed = await Read(written, filter: null, joinedDay: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var alike = await Read(written, filter: null, joinedDay: written);

        mixed.FailureResultCode().ShouldBe(21005, "DateOffsetsDiffer");
        alike.ShouldHaveSucceeded()!.Count.ShouldBe(1);
    }

    // A join whose key texts never differ in case alone keeps the same rows under either rule, so the server is not asked (FDW-8053).
    private static IInMemoryJoinPolicy NeverAsked() => new Mock<IInMemoryJoinPolicy>(MockBehavior.Strict).Object;

    // A record query reads a join target by name in the path of the queried container only (FDW-8945): a join that states that path is read, one that states another is refused.
    [Theory]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW8945")]
    [InlineData("OwnPath", true)]
    [InlineData("OtherPath", false)]
    public async Task AJoinThatStatesAPathIsReadOnlyInThePathOfTheQueriedContainer(string pathName, bool read)
    {
        IReadOnlyList<IReadOnlyDictionary<string, object?>> customers = [Customer(1, "north", 2020)];
        var inOwnPath = ContainerStub.Build("orders", "OwnPath", ("id", false), ("customer", true), ("region", true), ("year", true));
        var result = await RecordQueryEvaluator.Evaluate(
            [Order("A", 1, "north", 2020)], inOwnPath, filter: null,
            joins: [new JoinExpression { TargetContainerName = "customers", TargetPathName = pathName, JoinType = "INNER", JoinConditions = [("customer", "code")] }],
            loadJoinedRows: (_, _) => Task.FromResult<Result<JoinedRowsResult>>(Result<JoinedRowsResult>.Succeeded(new JoinedRowsResult(Customers, customers))),
            joinPolicy: NeverAsked(), logger: NullLogger<RecordQueryEvaluatorJoinTests>.Instance,
            cancellationToken: TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBe(read, result.CurrentMessage);
        if (!read)
            result.Messages.ShouldContain(message => string.Equals(message.Code, "CONNECTIONS-21021", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW6809")]
    public async Task OnePairKeepsEveryRowThatSharesIt()
    {
        (await Kept(("customer", "code"))).ShouldBe(["A", "B", "C", "D"]);
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW6809")]
    public async Task TheSecondPairDecidesWhichRowsMatch()
    {
        (await Kept(("customer", "code"), ("region", "home_region"))).ShouldBe(["A", "C"], "D's region is missing on both sides, which matches nothing");
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW6809")]
    public async Task EveryOneOfThreePairsMustHold()
    {
        (await Kept(("customer", "code"), ("region", "home_region"), ("year", "joined_year"))).ShouldBe(["A"]);
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW6809")]
    public async Task APairOnAColumnTheContainerDoesNotDeclareIsRefused()
    {
        var result = await RecordQueryEvaluator.Evaluate(
            [Order("A", 1, "north", 2020)], Orders, filter: null,
            joins: [new JoinExpression { TargetContainerName = "customers", JoinType = "INNER", JoinConditions = [("customer", "code"), ("region", "warehouse")] }],
            loadJoinedRows: (_, _) => Task.FromResult<Result<JoinedRowsResult>>(Result<JoinedRowsResult>.Succeeded(new JoinedRowsResult(Customers, [Customer(1, "north", 2020)]))),
            joinPolicy: NeverAsked(), logger: NullLogger<RecordQueryEvaluatorJoinTests>.Instance,
            cancellationToken: TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("warehouse");
    }

    [Theory]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW8053")]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task KeysThatDifferOnlyInCaseMatchAsTheServerChooses(bool ignoresCase, int matched)
    {
        var result = await Regions("NORTH", Result<bool>.Succeeded(ignoresCase));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Count.ShouldBe(matched);
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task AJoinFailsWhenItsKeysDifferOnlyInCaseAndTheServersChoiceCannotBeRead()
    {
        var result = await Regions("NORTH", Unread());

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe(Unread().CurrentMessage);
    }

    [Theory]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW8053")]
    [InlineData("north", 1)]
    [InlineData("south", 0)]
    public async Task AJoinWithNoKeysThatDifferOnlyInCaseDoesNotFailWhenTheServersChoiceCannotBeRead(string customerRegion, int matched)
    {
        var result = await Regions(customerRegion, Unread());

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Count.ShouldBe(matched);
    }

    // A connection a host builds while it starts has no policy (FDW-8053): a join with no case-only pair runs, one with such a pair is refused.
    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task WithoutAPolicyAJoinWithKeysThatDifferOnlyInCaseIsRefused()
    {
        var result = await Regions("NORTH", null);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("IInMemoryJoinPolicy");
    }

    [Fact]
    [Trait("Category", "RowQuery")]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task WithoutAPolicyAJoinWithNoKeysThatDifferOnlyInCaseRuns()
    {
        var result = await Regions("north", null);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Count.ShouldBe(1);
    }

    private static Result<bool> Unread() =>
        Failure.From(RecordQueryLog<RecordQueryEvaluatorJoinTests>.UnsupportedJoinShape(NullLogger<RecordQueryEvaluatorJoinTests>.Instance, "unread", 0));

    // One order in the region "north" joined to one customer's region, under a server that gives this answer when asked, or under no policy.
    private static Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>> Regions(string customerRegion, Result<bool>? choice) =>
        RecordQueryEvaluator.Evaluate(
            [Order("A", 1, "north", 2020)], Orders, filter: null,
            joins: [new JoinExpression { TargetContainerName = "customers", JoinType = "INNER", JoinConditions = [("region", "home_region")] }],
            loadJoinedRows: (_, _) => Task.FromResult<Result<JoinedRowsResult>>(Result<JoinedRowsResult>.Succeeded(new JoinedRowsResult(Customers, [Customer(1, customerRegion, 2020)]))),
            joinPolicy: choice is not { } chosen ? null : Mock.Of<IInMemoryJoinPolicy>(policy => policy.IgnoresCase(It.IsAny<CancellationToken>()) == Task.FromResult(chosen)),
            logger: NullLogger<RecordQueryEvaluatorJoinTests>.Instance,
            cancellationToken: TestContext.Current.CancellationToken);
}
