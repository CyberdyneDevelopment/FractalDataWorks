using System;
using System.Collections.Generic;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

// What a domain query reads of the domain table: the gateway that read it, the query as its search left it (which a count repeats), the rows with the one
// past the page among them, and each row's own description when the read joined it.
internal sealed record ConfigurationQueriedRows<TDomain>(
    IConfigurationGateway Gateway, DomainQuery Asked, List<TDomain> Rows, IReadOnlyDictionary<Guid, string>? Texts);
