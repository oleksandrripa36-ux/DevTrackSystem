using DevTrackSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevTrackSystem.Infrastructure;

public sealed class DevTrackDbContext(string databasePath) : DbContext
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Sprint> Sprints => Set<Sprint>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<Attachment> Attachments => Set<Attachment>();

    protected override void OnConfiguring(DbContextOptionsBuilder options) =>
        options.UseSqlite($"Data Source={databasePath}");

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<AppUser>().HasIndex(x => new { x.CompanyId, x.UserName }).IsUnique();
        model.Entity<AppUser>().Property(x => x.Role).HasConversion<string>();
        model.Entity<WorkItem>().Property(x => x.Type).HasConversion<string>();
        model.Entity<WorkItem>().Property(x => x.Priority).HasConversion<string>();
        model.Entity<WorkItem>().Property(x => x.Status).HasConversion<string>().IsConcurrencyToken();
        model.Entity<WorkItem>().HasMany(x => x.Attachments).WithOne(x => x.WorkItem).HasForeignKey(x => x.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<WorkItem>().HasMany(x => x.TimeEntries).WithOne(x => x.WorkItem).HasForeignKey(x => x.WorkItemId).OnDelete(DeleteBehavior.Cascade);
    }
}
