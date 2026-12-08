using Microsoft.EntityFrameworkCore;
namespace JobPlatform.Core;
public sealed class JobsDbContext(DbContextOptions<JobsDbContext> options) : DbContext(options)
{
    public DbSet<JobRecord> Jobs => Set<JobRecord>();
    public DbSet<JobAttempt> Attempts => Set<JobAttempt>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<JobRecord>().HasKey(x => x.Id);
        b.Entity<JobRecord>().HasIndex(x => new { x.OwnerId, x.CreatedAt });
        b.Entity<JobRecord>().HasIndex(x => new { x.Status, x.ScheduledAt });
        b.Entity<JobRecord>().Property(x => x.Status).HasConversion<string>();
        b.Entity<JobRecord>().HasMany(x => x.History).WithOne().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<OutboxMessage>().HasIndex(x => new { x.PublishedAt, x.CreatedAt });
        b.Entity<JobAttempt>().HasIndex(x => new { x.JobId, x.Number }).IsUnique();
    }
}
