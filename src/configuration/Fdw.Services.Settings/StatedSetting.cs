namespace Fdw.Services.Settings;

/// <summary>
/// What a read of a setting that succeeded found (FDW-8119): a stated value, or that nothing states one. A read that failed is a failed result and
/// never one of these, so nothing stated cannot be mistaken for a setting that could not be read, or for a value of the type's default.
/// </summary>
/// <typeparam name="T">The value's type.</typeparam>
public sealed class StatedSetting<T>
{
    private readonly T _value;

    private StatedSetting(bool isStated, T value)
    {
        IsStated = isStated;
        _value = value;
    }

    /// <summary>Gets the answer of a read that found nothing stating the setting.</summary>
    public static StatedSetting<T> Nothing { get; } = new(false, default!);

    /// <summary>Gets a value indicating whether a value is stated.</summary>
    public bool IsStated { get; }

    /// <summary>Makes the answer of a read that found a value.</summary>
    /// <param name="value">The value stated.</param>
    /// <returns>The answer.</returns>
    public static StatedSetting<T> Of(T value) => new(true, value);

    /// <summary>Gives the stated value.</summary>
    /// <param name="value">The value, when one is stated; meaningless otherwise.</param>
    /// <returns><see langword="true"/> when a value is stated.</returns>
    public bool TryGetValue(out T value)
    {
        value = _value;
        return IsStated;
    }
}
