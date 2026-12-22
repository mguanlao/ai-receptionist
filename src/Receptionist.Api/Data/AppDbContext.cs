using Microsoft.EntityFrameworkCore;

namespace Receptionist.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<MissedCall> MissedCalls => Set<MissedCall>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();

        // Phase 4 idempotency: same provider event can't be stored twice
        b.Entity<MissedCall>()
            .HasIndex(m => new { m.TenantId, m.ProviderEventId }).IsUnique();

        b.Entity<Appointment>().HasIndex(a => new { a.TenantId, a.Start });
        b.Entity<Conversation>().HasIndex(c => new { c.TenantId, c.CallerNumber });

        // Store enums as readable strings
        b.Entity<Appointment>().Property(a => a.Status).HasConversion<string>();
        b.Entity<Conversation>().Property(c => c.Status).HasConversion<string>();
        b.Entity<Message>().Property(m => m.Direction).HasConversion<string>();
    }
}