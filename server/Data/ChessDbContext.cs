using Microsoft.EntityFrameworkCore;

namespace Server.Data;

public class ChessDbContext : DbContext
{
    public ChessDbContext(DbContextOptions<ChessDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<MatchMetadata> Matches => Set<MatchMetadata>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Seed initial users for local testing
        modelBuilder.Entity<User>().HasData(
            new User { Username = "GrandmasterHikaru", Rating = 2850, PasswordHash = "hashed_pass" },
            new User { Username = "MagnusC", Rating = 2880, PasswordHash = "hashed_pass" },
            new User { Username = "LevyRozman", Rating = 2400, PasswordHash = "hashed_pass" },
            new User { Username = "PlayerOne", Rating = 1500, PasswordHash = "hashed_pass" },
            new User { Username = "PlayerTwo", Rating = 1500, PasswordHash = "hashed_pass" }
        );
    }
}
