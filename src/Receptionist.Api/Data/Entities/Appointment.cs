using System;

namespace Receptionist.Api.Data.Entities;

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
