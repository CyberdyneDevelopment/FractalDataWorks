using System;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Settings;
using Moq;

namespace Fdw.Tests;

/// <summary>
/// What a mock of <see cref="IEffectiveSettingsProvider"/> answers for a setting its test did not set up (FDW-8119): a read that succeeded and found nothing stating
/// it, as a host with no row of the setting answers, from <c>Read</c> in both its forms (FDW-9091). Without it a read nobody set up answers nothing at all, which no real provider does.
/// </summary>
/// <remarks>
/// Compiled into every test project that references <c>Fdw.Services.Settings</c> (see <c>tests/Directory.Build.props</c>). A test that wants a setting stated, or its
/// read to fail, sets that read up as usual; the setup wins over this.
/// </remarks>
internal sealed class UnstatedSettingsProvider : LookupOrFallbackDefaultValueProvider
{
    /// <summary>Gets the provider to give a mock as its <c>DefaultValueProvider</c>.</summary>
    internal static UnstatedSettingsProvider Instance { get; } = new();

    /// <inheritdoc />
    protected override object GetFallbackDefaultValue(Type type, Mock mock)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>) && type.GetGenericArguments()[0] is { IsGenericType: true } answer
            && answer.GetGenericTypeDefinition() == typeof(Result<>) && answer.GetGenericArguments()[0].IsGenericType
            && answer.GetGenericArguments()[0].GetGenericTypeDefinition() == typeof(StatedSetting<>))
        {
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(answer).Invoke(null, [GetFallbackDefaultValue(answer, mock)])!;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Result<>) && type.GetGenericArguments()[0] is { IsGenericType: true } stated
            && stated.GetGenericTypeDefinition() == typeof(StatedSetting<>))
        {
            var nothing = stated.GetProperty(nameof(StatedSetting<int>.Nothing))!.GetValue(null);
            return typeof(Result<>).MakeGenericType(stated).GetMethod(nameof(Result.Succeeded), [stated, typeof(IGenericMessage[])])!.Invoke(null, [nothing, (IGenericMessage[])[]])!;
        }

        return type.IsValueType ? Activator.CreateInstance(type)! : null!;
    }
}
