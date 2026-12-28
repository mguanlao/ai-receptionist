using System;

namespace Receptionist.Api.Data.Entities;

public class Tenant
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string TimeZone { get; set; }   // e.g. "Asia/Manila"
}
