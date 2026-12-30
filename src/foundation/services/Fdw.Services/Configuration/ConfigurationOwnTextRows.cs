using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

// Reads domain rows joined to each thing's own description (FDW-8143): every row is mapped to its record by the record's mapper, and its description taken from
// the gathered columns, which fails the read when the parts are broken. A paged read takes the descriptions of its page's rows only (FDW-8146).
internal static class ConfigurationOwnTextRows
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<ConfigurationRowsWithText<TDomain>>> Read<TDomain, TOwner>(
        IConfigurationGateway gateway, IDataCommand joinedRows, DataStoreTarget target, IConfigurationListSearch declared, IJoinExpression join, int? pageSize,
        ILogger<TOwner> logger, CancellationToken cancellationToken)
        where TDomain : DomainConfiguration
    {
        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(joinedRows, target, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<ConfigurationRowsWithText<TDomain>>();
        if (readValue is null)
            return Result<ConfigurationRowsWithText<TDomain>>.Succeeded(new ConfigurationRowsWithText<TDomain>(null, null));

        var mapper = PocoMapperCollection.ByName(typeof(TDomain).Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<TOwner>.DetachMapperMissing(logger, typeof(TDomain).Name));

        var records = new List<TDomain>();
        var texts = new Dictionary<Guid, string>();
        foreach (var row in readValue)
        {
            var mapped = mapper.MapFromDictionary(row, logger);
            if (!mapped.HasSucceeded(out var mappedValue) || mappedValue is not TDomain record)
                return mapped.PassUp<ConfigurationRowsWithText<TDomain>>();

            // The row a page reads past itself only says that another page follows: its description belongs to that page.
            if (pageSize is not { } size || records.Count < size)
            {
                var taken = await declared.Descriptions.Take(row, join, declared.DescriptionType, record.Id, text => texts[record.Id] = text, cancellationToken).ConfigureAwait(false);
                if (!taken.IsSuccess)
                    return taken.PassUp<ConfigurationRowsWithText<TDomain>>();
            }

            records.Add(record);
        }

        return Result<ConfigurationRowsWithText<TDomain>>.Succeeded(new ConfigurationRowsWithText<TDomain>(records, texts));
    }
}
