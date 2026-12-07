using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OpenHdt.Database.Mapping;

/// <summary>A time as round-trip ISO 8601 text; the SQLite provider would write its own format.</summary>
internal sealed class TimestampConverter() : ValueConverter<DateTimeOffset, string>(
    value => value.ToString("O", CultureInfo.InvariantCulture),
    text => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
