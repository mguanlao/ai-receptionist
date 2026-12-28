using System;

namespace Receptionist.Api.Data.Entities;

public class MissedCall
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string CallerNumber { get; set; } = "";
    public DateTime OccurredAt { get; set; }         // UTC
    public string ProviderEventId { get; set; } = "";
}
