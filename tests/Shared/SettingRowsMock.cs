using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Tests;

/// <summary>
/// Makes a mock setting provider answer a read by its rows' fields (FDW-10475): the filter it states, the domain records that filter selects and the member of each.
/// A read of the whole list is left as the test set it up.
/// </summary>
internal static class SettingRowsMock
{
    internal static void HoldsRows<TProvider, TRow>(this Mock<TProvider> provider, Func<Result<IReadOnlyList<TRow>>> rows)
        where TProvider : class, IDomainConfigurationProvider<TRow>, IDomainRecordProvider<DomainConfiguration>, IConfigurationImplementationRows
        where TRow : class, IImplementationConfiguration
    {
        provider.Setup(p => p.ImplementationRows(It.IsAny<IReadOnlyList<IFilterNode>>())).Returns((IReadOnlyList<IFilterNode> conditions) =>
            Result<IFilterNode>.Succeeded(new RelatedRowsFilter
            {
                TargetContainerName = "Rows",
                KeyConditions = [("RowId", "DomainRowId")],
                TargetFilter = new FilterGroup { Operator = LogicalOperator.And, Nodes = conditions },
            }));
        provider.Setup(p => p.Get(It.Is<DomainQuery>(query => ByRows(query)), It.IsAny<CancellationToken>()))
            .Returns((DomainQuery query, CancellationToken _) => Task.FromResult(Records(query, rows())));
        provider.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, CancellationToken _) => Task.FromResult(Member(id, rows())));
    }

    private static bool ByRows(DomainQuery query) => query.Filter?.Root is RelatedRowsFilter;

    private static Result<TRow> Member<TRow>(Guid id, Result<IReadOnlyList<TRow>> rows)
        where TRow : class, IImplementationConfiguration
    {
        if (!rows.HasSucceeded(out var held) || held is null)
        {
            return rows.PassUp<TRow>();
        }

        return held.FirstOrDefault(row => row.Id == id) is { } found ? Result<TRow>.Succeeded(found) : Result<TRow>.NoValue();
    }

    private static Result<ConfigurationPage<DomainConfiguration>> Records<TRow>(DomainQuery query, Result<IReadOnlyList<TRow>> rows)
        where TRow : class, IImplementationConfiguration
    {
        if (!rows.HasSucceeded(out var held) || held is null)
        {
            return rows.PassUp<ConfigurationPage<DomainConfiguration>>();
        }

        var conditions = ((FilterGroup)((RelatedRowsFilter)query.Filter!.Root!).TargetFilter!).Nodes.Cast<FilterCondition>().ToList();
        List<DomainConfiguration> records = [];
        foreach (var row in held.Where(row => conditions.All(condition => Meets(row, condition))))
        {
            if (row.Id == Guid.Empty)
            {
                row.Id = Guid.CreateVersion7();
            }

            records.Add(new DomainConfiguration { Id = row.Id, Name = row.Name });
        }

        return Result<ConfigurationPage<DomainConfiguration>>.Succeeded(
            new ConfigurationPage<DomainConfiguration>(0, records.Count, false, _ => records.ToAsyncEnumerable()));
    }

    private static bool Meets(object row, FilterCondition condition)
    {
        var value = row.GetType().GetProperty(condition.PropertyName)!.GetValue(row);
        return condition.Value is IEnumerable wanted and not string
            ? wanted.Cast<object?>().Any(one => Same(value, one))
            : Same(value, condition.Value);
    }

    private static bool Same(object? left, object? right)
        => left is string text ? string.Equals(text, right as string, StringComparison.OrdinalIgnoreCase) : Equals(left, right);
}
