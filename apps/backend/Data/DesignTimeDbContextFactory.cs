using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace VisoHelp.Api.Data;

/// <summary>So para `dotnet ef migrations add` (nao conecta em banco real).</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<VisoHelpDbContext>
{
    public VisoHelpDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<VisoHelpDbContext>()
            .UseNpgsql("Host=localhost;Database=visohelp_design;Username=design;Password=design")
            .Options;
        return new VisoHelpDbContext(options);
    }
}
