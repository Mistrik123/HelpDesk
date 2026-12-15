namespace HelpDesk.Data.Models;

public partial class TicketStatusHistory
{
    public int Id { get; set; }

    public int TicketId { get; set; }

    public string FromStatus { get; set; } = string.Empty;

    public string ToStatus { get; set; } = string.Empty;

    public DateTimeOffset ChangedAt { get; set; }

    public int ChangedBy { get; set; }

    public virtual Employee ChangedByNavigation { get; set; } = null!;

    public virtual Ticket Ticket { get; set; } = null!;
}