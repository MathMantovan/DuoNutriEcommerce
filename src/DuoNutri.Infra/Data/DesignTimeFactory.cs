using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DuoNutri.Infra.Data;

/// <summary>Usada apenas pelas ferramentas do EF (dotnet ef migrations ...).</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=painel;Username=painel;Password=painel").Options);
}
