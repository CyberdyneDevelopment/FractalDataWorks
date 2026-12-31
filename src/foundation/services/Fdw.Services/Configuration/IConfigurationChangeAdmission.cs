using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>A provider that judges a save or a delete in its unit of work, before any row is written.</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation configuration.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfigurationChangeAdmission<in TImplementationConfiguration>
{
    /// <summary>Judges the making of a member.</summary>
    /// <param name="record">The member to be made.</param>
    /// <param name="placeStated">Whether the write states its place, which the placement judges itself.</param>
    /// <param name="unit">The unit of the save.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why the member may not be made.</returns>
    Task<Result> AdmitsNew(TImplementationConfiguration record, bool placeStated, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Judges a change of a stored member.</summary>
    /// <param name="stored">The member as stored.</param>
    /// <param name="record">The member as it is to be written.</param>
    /// <param name="unit">The unit of the save.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why the member may not be changed.</returns>
    Task<Result> AdmitsChange(ConfigurationStoredMember stored, TImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Judges the delete of a stored member.</summary>
    /// <param name="stored">The member as stored.</param>
    /// <param name="unit">The unit of the delete.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why the member may not be deleted.</returns>
    Task<Result> AdmitsDelete(ConfigurationStoredMember stored, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
