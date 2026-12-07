using Microsoft.EntityFrameworkCore;
using OpenHdt.Database.Mapping;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Repositories;

/// <summary>
/// Reads one register set back into the model the converter writes: entries with references between them. One query
/// with identity resolution, so an entry two others point at comes back as one instance. A value the schema does not
/// allow is <see cref="InvalidDataException"/>.
/// </summary>
internal static class RegisterSetLoader
{
    public static RegisterSetContent Load(RegisterDatabaseContext context, long setId)
    {
        try
        {
            return context.Sets
                .AsNoTrackingWithIdentityResolution()
                .AsSplitQuery()
                .Where(s => EF.Property<long>(s, RegisterDatabaseContext.Id) == setId)
                .Include(s => s.FieldSets.OrderBy(f => EF.Property<long>(f, RegisterDatabaseContext.Id)))
                    .ThenInclude(f => f.Fields.OrderBy(f => EF.Property<long>(f, RegisterDatabaseContext.Id)))
                    .ThenInclude(f => f.Values.OrderBy(v => EF.Property<long>(v, RegisterDatabaseContext.Id)))
                .Include(s => s.Registers.OrderBy(r => EF.Property<long>(r, RegisterDatabaseContext.Id)))
                    .ThenInclude(r => r.FieldSet)
                .Include(s => s.Combinations.OrderBy(c => EF.Property<long>(c, RegisterDatabaseContext.Id)))
                    .ThenInclude(c => c.FieldSet)
                .Include(s => s.Combinations)
                    .ThenInclude(c => c.PartLinks)
                    .ThenInclude(p => p.Register)
                .Include(s => s.Compounds.OrderBy(c => EF.Property<long>(c, RegisterDatabaseContext.Id)))
                    .ThenInclude(c => c.FieldSet)
                .Include(s => s.Compounds)
                    .ThenInclude(c => c.Read)
                .Include(s => s.Compounds)
                    .ThenInclude(c => c.WriteLinks)
                    .ThenInclude(w => w.Register)
                .Include(s => s.CacheArrays.OrderBy(a => EF.Property<long>(a, RegisterDatabaseContext.Id)))
                    .ThenInclude(a => a.Address)
                .Include(s => s.CacheArrays)
                    .ThenInclude(a => a.Data)
                .Single();
        }
        catch (Exception e) when (Unallowed(e) is { } cause)
        {
            throw new InvalidDataException($"register set {setId}: {cause.Message}", cause);
        }
    }

    // EF Core may wrap what a converter or the reader threw; an integer too wide for its property is an overflow
    private static Exception? Unallowed(Exception e) =>
        e switch
        {
            InvalidDataException or OverflowException => e,
            InvalidOperationException { InnerException: { } inner } => Unallowed(inner),
            _ => null,
        };
}
