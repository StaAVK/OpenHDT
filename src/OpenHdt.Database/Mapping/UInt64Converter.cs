using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OpenHdt.Database.Mapping;

/// <summary>
/// A 64-bit value as an SQLite integer, which is signed: the bits are kept, so an address above
/// <see cref="long.MaxValue"/> is stored negative.
/// </summary>
internal sealed class UInt64Converter() : ValueConverter<ulong, long>(value => unchecked((long)value), stored => unchecked((ulong)stored));
