using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations;

/// <summary>The label of a workspace resource or a note whose subject is a calculation: the calculation's name (FDW-11242).</summary>
public sealed class CalculationSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly Func<IDomainRecordProvider<CalculationEntityDomainConfiguration>> _calculations;
    private readonly ILogger<CalculationSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="CalculationSubjectLabelSource"/> class.</summary>
    /// <param name="calculations">Gives the provider that reads the calculations, asked for at the first read.</param>
    /// <param name="logger">The logger.</param>
    public CalculationSubjectLabelSource(Func<IDomainRecordProvider<CalculationEntityDomainConfiguration>> calculations, ILogger<CalculationSubjectLabelSource>? logger = null)
    {
        _calculations = calculations;
        _logger = logger ?? NullLogger<CalculationSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => CalculationItemType.KindName;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _calculations().Get(subjectIds, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        if (readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue.Where(member => member.Name.Length > 0).ToDictionary(member => member.Id, member => member.Name));
    }
}
