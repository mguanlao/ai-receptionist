using Microsoft.EntityFrameworkCore;
using Receptionist.Api.Data.Entities;

namespace Receptionist.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<MissedCall> MissedCalls => Set<MissedCall>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();

    private Guid? CurrentTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();

        // Restrict deletes on every foreign key that points to Tenant
        var tenantForeignKeys = b.Model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(fk => fk.PrincipalEntityType.ClrType == typeof(Tenant));

        foreach (var foreignKey in tenantForeignKeys)
        {
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }

        // Phase 4 idempotency: same provider event can't be stored twice
        b.Entity<MissedCall>()
            .HasIndex(m => new { m.TenantId, m.ProviderEventId }).IsUnique();

        b.Entity<Appointment>().HasIndex(a => new { a.TenantId, a.Start });
        b.Entity<Conversation>().HasIndex(c => new { c.TenantId, c.CallerNumber });

        // Store enums as readable strings
        b.Entity<Appointment>().Property(a => a.Status).HasConversion<string>();
        b.Entity<Conversation>().Property(c => c.Status).HasConversion<string>();
        b.Entity<Message>().Property(m => m.Direction).HasConversion<string>();

        b.Entity<Appointment>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<MissedCall>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        b.Entity<Conversation>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}