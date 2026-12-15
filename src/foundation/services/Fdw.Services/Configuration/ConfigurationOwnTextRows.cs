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
    internal static async Task<IGenericResult<ConfigurationRowsWithText<TDomain>>> Read<TDomain>(
        IConfigurationGateway gateway, IDataCommand joinedRows, DataStoreTarget target, IConfigurationListSearch declared, IJoinExpression join, int? pageSize,
        ILogger logger, CancellationToken cancellationToken)
        where TDomain : DomainConfiguration
    {
        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(joinedRows, target, cancellationToken).ConfigureAwait(false);
        if (!read.IsSuccess)
            return read.ToNewResult<ConfigurationRowsWithText<TDomain>>();
        if (read.Value is null)
            return GenericResult<ConfigurationRowsWithText<TDomain>>.Success(new ConfigurationRowsWithText<TDomain>(null, null));

        var mapper = PocoMapperCollection.ByName(typeof(TDomain).Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult<ConfigurationRowsWithText<TDomain>>.Failure(DefaultConfigurationProviderLog.DetachMapperMissing(logger, typeof(TDomain).Name));

        var records = new List<TDomain>();
        var texts = new Dictionary<Guid, string>();
        foreach (var row in read.Value)
        {
            var mapped = mapper.MapFromDictionary(row, logger);
            if (mapped.IsFailure || mapped.Value is not TDomain record)
                return mapped.ToNewResult<ConfigurationRowsWithText<TDomain>>();

            // The row a page reads past itself only says that another page follows: its description belongs to that page.
            if (pageSize is not { } size || records.Count < size)
            {
                var taken = await declared.Descriptions.Take(row, join, declared.DescriptionType, record.Id, text => texts[record.Id] = text, cancellationToken).ConfigureAwait(false);
                if (taken.IsFailure)
                    return taken.ToNewResult<ConfigurationRowsWithText<TDomain>>();
            }

            records.Add(record);
        }

        return GenericResult<ConfigurationRowsWithText<TDomain>>.Success(new ConfigurationRowsWithText<TDomain>(records, texts));
    }
}
