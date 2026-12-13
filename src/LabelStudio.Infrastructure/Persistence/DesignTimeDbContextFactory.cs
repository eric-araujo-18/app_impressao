using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Usado apenas por <c>dotnet ef</c> para criar migrações; nenhum banco real é aberto.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<LabelStudioDbContext>
{
    public LabelStudioDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<LabelStudioDbContext>();
        DatabaseOptions.Configure(builder, "design-time.db");
        return new LabelStudioDbContext(builder.Options);
    }
}
