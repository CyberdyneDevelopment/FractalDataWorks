using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Commands.Project.Commands;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SqlServer.Dac.Model;

namespace Fdw.Sql.Commands.Project.Translators;

[TypeOption(typeof(SqlProjectTranslators), "GetObjectInfo", RestrictToCurrentCompilation = true)]
public sealed class GetObjectInfoTranslator : SqlCommandTranslatorBase<GetObjectInfoCommand, QueryResult<SqlObjectDetail>>
{
    public GetObjectInfoTranslator() : base("GetObjectInfo", "Returns metadata for one object.") { }

    [ReturnsResultCodes(21000, 31000)]
    public override Task<Result<QueryResult<SqlObjectDetail>>> Translate(
        GetObjectInfoCommand command,
        ISqlWorkspace workspace,
        CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<GetObjectInfoTranslator>.Instance;
        GetObjectInfoTranslatorLog<GetObjectInfoTranslator>.Translating(logger, command.ObjectName ?? string.Empty, command.Schema ?? string.Empty);

        if (string.IsNullOrWhiteSpace(command.ObjectName))
            return Task.FromResult<Result<QueryResult<SqlObjectDetail>>>(
                Failure.From(GetObjectInfoTranslatorLog<GetObjectInfoTranslator>.ObjectNameRequired(logger)));

        var match = workspace.Model.GetObjects(DacQueryScopes.Default)
            .FirstOrDefault(o =>
            {
                var parts = o.Name.Parts;
                var name = parts.Count >= 1 ? parts[parts.Count - 1] : string.Empty;
                var schema = parts.Count >= 2 ? parts[parts.Count - 2] : null;
                var nameMatch = string.Equals(name, command.ObjectName, System.StringComparison.OrdinalIgnoreCase);
                if (!nameMatch) return false;
                if (string.IsNullOrWhiteSpace(command.Schema)) return true;
                return string.Equals(schema, command.Schema, System.StringComparison.OrdinalIgnoreCase);
            });

        if (match is null)
            return Task.FromResult<Result<QueryResult<SqlObjectDetail>>>(
                Failure.From(GetObjectInfoTranslatorLog<GetObjectInfoTranslator>.ObjectNotFound(logger, command.ObjectName)));

        var scriptText = TryGetScript(match, logger);

        var detail = new SqlObjectDetail(
            Name: match.Name.Parts[match.Name.Parts.Count - 1],
            FullName: match.Name.ToString(),
            Kind: match.ObjectType.Name,
            Definition: scriptText);

        GetObjectInfoTranslatorLog<GetObjectInfoTranslator>.ObjectFound(logger, detail.FullName, detail.Kind);
        return Task.FromResult<Result<QueryResult<SqlObjectDetail>>>(
            Result<QueryResult<SqlObjectDetail>>.Succeeded(new QueryResult<SqlObjectDetail>($"Object '{detail.FullName}' ({detail.Kind})", detail)));
    }

    private static string? TryGetScript(TSqlObject obj, ILogger<GetObjectInfoTranslator> logger)
    {
        try
        {
            return obj.GetScript();
        }
        catch (Exception ex)
        {
            _ = ex.Message;
            GetObjectInfoTranslatorLog<GetObjectInfoTranslator>.ScriptUnavailable(logger, obj.Name.ToString(), obj.ObjectType.Name);
            return null;
        }
    }
}
