using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Configuration;

/// <summary>The framework's <see cref="ISlotValues"/>: fills a row's placeholders as <see cref="SlotPlaceholders.Resolve"/> does (FDW-8433).</summary>
public sealed class SlotValues : ISlotValues
{
    private readonly ILogger<SlotValues> _logger;

    /// <summary>Initializes a new instance of the <see cref="SlotValues"/> class.</summary>
    /// <param name="logger">The logger the filling reports to.</param>
    public SlotValues(ILogger<SlotValues>? logger = null) => _logger = logger ?? NullLogger<SlotValues>.Instance;

    /// <inheritdoc />
    public IGenericResult<string> Fill(string text, string owner) => SlotPlaceholders.Resolve(text, owner, _logger);
}
