using System;
using System.Collections.Generic;

namespace Fdw.Services.Configuration;

// The domain rows of one read, and each thing's own description when the read joined it; no texts when the read joined none, so they are read another way.
internal sealed record ConfigurationRowsWithText<TDomain>(List<TDomain>? Rows, IReadOnlyDictionary<Guid, string>? Texts);
