using System;
using System.Collections.Generic;
using Fdw.Protocols.Tds.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Protocols.Tds;

/// <summary>
/// An RPC request (MS-TDS 2.2.6.6): ALL_HEADERS, the procedure by name or well-known id, then its
/// parameters.
/// </summary>
/// <remarks>
/// One procedure per request. A client batching several RPCs into one message is refused: that is how a
/// client sends batched writes, and this server serves reads.
/// </remarks>
public sealed class RpcRequest
{
    private const ushort ProcedureIdMarker = 0xFFFF;
    private const byte OutputFlag = 0x01;
    private const byte BatchFlag = 0xFF;
    private const byte NoExecFlag = 0xFE;

    private RpcRequest(string procedureName, IReadOnlyList<RpcParameter> parameters)
    {
        ProcedureName = procedureName;
        Parameters = parameters;
    }

    /// <summary>Gets the procedure's name, as named or as its well-known id stands for.</summary>
    public string ProcedureName { get; }

    /// <summary>Gets the parameters in the order they were sent.</summary>
    public IReadOnlyList<RpcParameter> Parameters { get; }

    /// <summary>Parses an RPC payload.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="payload">The message payload.</param>
    /// <param name="logger">The logger for a malformed or unsupported message.</param>
    /// <returns>The request, or the refusal.</returns>
    [ReturnsResultCodes(20001, 90004, 91010)]
    public static Result<RpcRequest> Parse<TOwner>(byte[] payload, ILogger<TOwner> logger)
    {
        var reader = new TdsPayloadReader(payload);
        AllHeaders.Skip(reader);

        var nameLength = reader.ReadUInt16();
        var name = nameLength == ProcedureIdMarker
            ? RpcProcedureIds.NameOf(reader.ReadUInt16())
            : reader.ReadUnicode(nameLength);
        reader.ReadUInt16();

        if (reader.Overrun || name.Length == 0)
            return Malformed(logger, "it names no procedure this protocol defines");

        var parameters = new List<RpcParameter>();
        while (reader.Remaining > 0)
        {
            var parameter = ReadParameter(reader, logger);
            if (!parameter.HasSucceeded(out var parameterValue))
                return parameter.PassUp<RpcRequest>();

            parameters.Add(parameterValue!);
        }

        return Result<RpcRequest>.Succeeded(new RpcRequest(name, parameters));
    }

    [ReturnsResultCodes(20001, 90004)]
    private static Result<RpcParameter> ReadParameter<TOwner>(TdsPayloadReader reader, ILogger<TOwner> logger)
    {
        var first = reader.BytesAt(reader.Position, 1);
        if (first.Length == 1 && first[0] is BatchFlag or NoExecFlag)
            return Failure.From(TdsProtocolLog<TOwner>.NotSupported(logger, "several RPCs batched in one request"));

        var name = reader.ReadByteLengthUnicode();
        var status = reader.ReadByte();
        if (!TdsTypeInfo.TryRead(reader, out var typeInfo))
            return Failure.From(TdsProtocolLog<TOwner>.NotSupported(logger,
                $"parameter '{name}' of type 0x{typeInfo.TypeId:X2}"));

        if (!TdsValueReader.TryRead(reader, typeInfo, out var value, out var problem))
            return Failure.From(TdsProtocolLog<TOwner>.NotSupported(logger, $"parameter '{name}' as {problem}"));

        if (reader.Overrun)
            return Failure.From(TdsProtocolLog<TOwner>.Malformed(logger, "RPC request", $"parameter '{name}' runs past the end of the payload"));

        return Result<RpcParameter>.Succeeded(new RpcParameter(name, (status & OutputFlag) != 0, typeInfo, value));
    }

    [ReturnsResultCodes(20001)]
    private static Result<RpcRequest> Malformed<TOwner>(ILogger<TOwner> logger, string reason)
        => Failure.From(TdsProtocolLog<TOwner>.Malformed(logger, "RPC request", reason));
}
