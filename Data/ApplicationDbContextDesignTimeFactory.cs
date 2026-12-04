using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AirlineReservation.Data;

// Design-time factory so `dotnet ef` can resolve the DbContext without a live database.
// The connection string below is a design-time placeholder (no real credentials); it is
// never used at runtime. The generated migrations target SQL Server.
public class ApplicationDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
        optionsBuilder.UseSqlServer("Server=localhost;Database=AirLineReservation;Trusted_Connection=True;");
        return new ApplicationDbContext(optionsBuilder.Options);
    }
}
