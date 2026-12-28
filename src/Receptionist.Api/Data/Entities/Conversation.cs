using System;

namespace Receptionist.Api.Data.Entities;

public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string CallerNumber { get; set; } = "";
    public ConversationStatus Status { get; set; } = ConversationStatus.Active;
}
