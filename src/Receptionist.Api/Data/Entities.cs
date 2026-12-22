namespace Receptionist.Api.Data;

public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string TimeZone { get; set; } = "UTC";   // IANA id, e.g. "Pacific/Auckland"
}

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "owner";
}

public enum AppointmentStatus { Scheduled, Cancelled }

public class Appointment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string CallerNumber { get; set; } = "";
    public string? CallerName { get; set; }
    public string? Service { get; set; }
    public DateTime Start { get; set; }              // UTC
    public int DurationMinutes { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Scheduled;
}

public class MissedCall
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string CallerNumber { get; set; } = "";
    public DateTime OccurredAt { get; set; }         // UTC
    public string ProviderEventId { get; set; } = "";
}

public enum ConversationStatus { Active, HandedOff, Closed }

public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string CallerNumber { get; set; } = "";
    public ConversationStatus Status { get; set; } = ConversationStatus.Active;
}

public enum MessageDirection { Inbound, Outbound }

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public MessageDirection Direction { get; set; }
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}