using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>One domain of a scope test, over its real provider.</summary>
/// <typeparam name="T">The domain's implementation contract.</typeparam>
/// <param name="domain">The domain's provider, not limited.</param>
/// <param name="name">The domain.</param>
/// <param name="implementation">The implementation its members have.</param>
/// <param name="record">Makes a record that belongs to an organization, or to the whole tenant.</param>
internal sealed class ScopedDomain<T>(IDomainConfigurationProvider<T> domain, string name, string implementation, Func<Guid?, T> record) : IScopedDomain
    where T : IImplementationConfiguration
{
    private IScopedConfigurationProvider<T>? _limited;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IScopedConfigurationProvider<T> Limited => _limited.ShouldNotBeNull();

    public async Task<(Guid Id, string Name)> Make(Guid? organization)
    {
        var member = $"scoped-{Guid.CreateVersion7():N}";
        var made = record(organization);
        var saved = await domain.Save(made, name, implementation, member, Token);
        saved.IsSuccess.ShouldBeTrue(string.Join(" | ", saved.Messages.Select(message => message.Message)));
        return (made.Id, member);
    }

    public async Task<Result> Limit(ConfigurationScopeBase scope)
    {
        var limited = await domain.ShouldBeAssignableTo<IScopableConfigurationProvider<T>>()!.Within(scope, Token);
        _limited = limited.HasSucceeded(out var scoped) ? scoped : null;
        return limited.WithoutValue();
    }

    public async Task<Guid?> Find(string name) => IdOf(await Limited.Get(name, ConfigurationLevels.WholeAggregate, Token));

    public async Task<Guid?> Find(Guid id) => IdOf(await Limited.Get(id, ConfigurationLevels.WholeAggregate, Token));

    public async Task<(IReadOnlyList<Guid> Ids, long Total)> List()
    {
        var page = await Limited.Get(new DomainQuery(null, null, 0, 500, includeTotal: true, null), ConfigurationLevels.RecordOnly, ConfigurationReadOptions.Whole, Token);
        var asked = page.ShouldHaveSucceeded();
        var members = await asked.Items.ToListAsync(Token);
        return ([.. members.Select(member => member.Id)], asked.Total.ShouldNotBeNull());
    }

    public Task<Result> Create(string member, Guid? organization) => Limited.Create(record(organization), name, implementation, member, Token);

    public Task<Result> Save(string member, Guid? organization) => Limited.Save(record(organization), name, implementation, member, Token);

    public Task<Result> Update(Guid id, string member, Guid? organization)
    {
        var changed = record(organization);
        changed.Id = id;
        return Limited.Update(changed, name, implementation, member, Token);
    }

    public Task<Result> Delete(Guid id) => Limited.Delete(id, Token);

    public Task<Result> Delete(string member) => Limited.Delete(member, Token);

    private static Guid? IdOf(Result<T> read)
    {
        (read.IsSuccess || read.IsNone).ShouldBeTrue(string.Join(" | ", read.Messages.Select(message => message.Message)));
        return read.HasSucceeded(out var member) && member is not null ? member.Id : null;
    }
}
