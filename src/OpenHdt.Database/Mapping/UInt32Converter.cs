using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OpenHdt.Database.Mapping;

/// <summary>A 32-bit value as an SQLite integer; a stored value outside 32 bits is <see cref="OverflowException"/>.</summary>
internal sealed class UInt32Converter() : ValueConverter<uint, long>(value => value, stored => checked((uint)stored));
