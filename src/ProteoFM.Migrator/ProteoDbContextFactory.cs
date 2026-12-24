using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ProteoFM.Modules;
using ProteoFM.Modules.Data;

namespace ProteoFM.Migrator;

/// <summary>Builds the context that owns migrations. The design tools use it without a database.</summary>
public sealed class ProteoDbContextFactory : IDesignTimeDbContextFactory<ProteoDbContext>
{
    public static string MigrationsAssembly { get; } = typeof(ProteoDbContextFactory).Assembly.GetName().Name!;

    public static DbContextOptions<ProteoDbContext> CreateOptions(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<ProteoDbContext>();
        ModuleServices.ConfigureDatabase(builder, connectionString, MigrationsAssembly);
        return builder.Options;
    }

    public ProteoDbContext CreateDbContext(string[] args) =>
        new(CreateOptions("Host=localhost;Database=design_time_only"), new TenantContext());
}
