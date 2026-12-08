using System.Globalization;

namespace Engine.Core;

/// <summary>
/// Converts loaded or stored values to the type a caller asks for. Conversions are strict: numbers
/// convert between numeric types only when no information is lost, and strings are never parsed
/// (a quoted <c>"5"</c> in YAML is a string on purpose).
/// </summary>
internal static class ValueConverter
{
    /// <summary>Converts a non-null value to <typeparamref name="T"/>, or throws <see cref="InvalidCastException"/>.</summary>
    /// <param name="what">Describes the value in error messages, e.g. <c>"state path 'a.b'"</c>.</param>
    public static T Convert<T>(object value, string what)
    {
        if (value is T typed)
            return typed;

        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (IsNumber(value) && IsNumericType(target))
            return (T)ConvertNumber(value, target, what);

        throw new InvalidCastException($"{what} is {Describe(value)}, expected {target.Name}.");
    }

    /// <summary>
    /// Converts a list value to a list of <typeparamref name="T"/>. A null value gives an empty list.
    /// Throws <see cref="InvalidCastException"/> if the value is not a list or an element does not convert.
    /// </summary>
    public static IReadOnlyList<T> ConvertList<T>(object? value, string what)
    {
        switch (value)
        {
            case null:
                return [];
            case IReadOnlyList<T> already:
                return already;
            case not IReadOnlyList<object?>:
                throw new InvalidCastException($"{what} is {Describe(value)}, expected a list.");
        }

        var list = (IReadOnlyList<object?>)value;
        var result = new List<T>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var element = list[i];
            if (element is null)
            {
                if (default(T) is not null)
                    throw new InvalidCastException($"{what}[{i}] is null, expected {typeof(T).Name}.");
                result.Add(default!);
            }
            else
            {
                result.Add(Convert<T>(element, $"{what}[{i}]"));
            }
        }

        return result;
    }

    public static bool IsNumber(object value) => value is
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;

    public static string Describe(object? value) => value switch
    {
        null => "null",
        string s => $"the string \"{s}\"",
        IReadOnlyDictionary<string, object?> => "a map",
        IReadOnlyList<object?> => "a list",
        _ => $"a {value.GetType().Name} ({value})",
    };

    private static bool IsNumericType(Type type) =>
        type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort)
        || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
        || type == typeof(float) || type == typeof(double) || type == typeof(decimal);

    private static bool IsIntegralType(Type type) =>
        type != typeof(float) && type != typeof(double) && type != typeof(decimal);

    private static object ConvertNumber(object value, Type target, string what)
    {
        if (IsIntegralType(target) && value is float or double or decimal)
        {
            var d = System.Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (!double.IsFinite(d) || Math.Floor(d) != d)
                throw new InvalidCastException($"{what} is {Describe(value)}, which is not a whole number; expected {target.Name}.");
        }

        try
        {
            return System.Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            throw new InvalidCastException($"{what} is {Describe(value)}, which does not fit in {target.Name}.");
        }
    }
}
