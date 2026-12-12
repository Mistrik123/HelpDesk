namespace HelpDesk.Data.Models;

public partial class Ticket
{
    public int Id { get; set; }

    public int AuthorId { get; set; }

    public int EquipmentId { get; set; }

    public int? AssigneeId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Priority { get; set; } = "Normal";

    public string Status { get; set; } = "New";

    public DateTimeOffset CreatedAt { get; set; }

    public virtual Employee? Assignee { get; set; }

    public virtual Employee Author { get; set; } = null!;

    public virtual ICollection<Comment> Comments { get; set; } = new List<Comment>();

    public virtual Equipment Equipment { get; set; } = null!;

    public virtual ICollection<TicketStatusHistory> TicketStatusHistories { get; set; } = new List<TicketStatusHistory>();
}