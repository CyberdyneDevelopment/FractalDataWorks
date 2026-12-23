using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>One domain of a scope test, without its implementation contract, so one test runs over each of the three.</summary>
internal interface IScopedDomain
{
    /// <summary>Makes a member through the domain's own provider.</summary>
    Task<(Guid Id, string Name)> Make(Guid? organization);

    /// <summary>Limits the domain's provider.</summary>
    Task<IGenericResult> Limit(ConfigurationScopeBase scope);

    /// <summary>The id of the member the limited provider finds by name; null when it finds none.</summary>
    Task<Guid?> Find(string name);

    /// <summary>The id of the member the limited provider finds by id; null when it finds none.</summary>
    Task<Guid?> Find(Guid id);

    /// <summary>The ids the limited provider lists, and its total.</summary>
    Task<(IReadOnlyList<Guid> Ids, long Total)> List();

    /// <summary>Makes a member through the limited provider.</summary>
    Task<IGenericResult> Create(string name, Guid? organization);

    /// <summary>Saves a record under a name through the limited provider.</summary>
    Task<IGenericResult> Save(string name, Guid? organization);

    /// <summary>Updates a member through the limited provider.</summary>
    Task<IGenericResult> Update(Guid id, string name, Guid? organization);

    /// <summary>Deletes a member through the limited provider.</summary>
    Task<IGenericResult> Delete(Guid id);

    /// <summary>Deletes a member through the limited provider.</summary>
    Task<IGenericResult> Delete(string name);
}
