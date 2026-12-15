namespace HelpDesk.Data.Models;

public partial class Comment
{
    public int Id { get; set; }

    public int TicketId { get; set; }

    public int AuthorId { get; set; }

    public string Content { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public virtual Employee Author { get; set; } = null!;

    public virtual Ticket Ticket { get; set; } = null!;
}