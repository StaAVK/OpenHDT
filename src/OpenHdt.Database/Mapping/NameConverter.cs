using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OpenHdt.Database.Mapping;

/// <summary>An enum stored by its name; a name the enum does not have is <see cref="InvalidDataException"/>.</summary>
internal sealed class NameConverter<T>() : ValueConverter<T, string>(value => value.ToString(), text => Parse(text))
    where T : struct, Enum
{
    private static T Parse(string text) =>
        Enum.TryParse<T>(text, ignoreCase: false, out var value) && Enum.IsDefined(value)
            ? value
            : throw new InvalidDataException($"'{text}' is not a {typeof(T).Name}");
}
