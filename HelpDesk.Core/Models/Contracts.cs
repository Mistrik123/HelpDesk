namespace HelpDesk.Core;

public enum Status { New, InProgress, Resolved, Closed, Cancelled }
public enum Priority { Low, Normal, High, Critical }

public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}
public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

public class DirectoryItem
{
    public int Id { get; }
    public string Name { get; }
    public string Detail { get; }
    public string Department { get; }

    public DirectoryItem(int id, string name, string detail, string department)
    {
        Id = id;
        Name = name;
        Detail = detail;
        Department = department;
    }
}

public class TicketInput
{
    public int AuthorId { get; set; }
    public int EquipmentId { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public Priority Priority { get; set; }
    public int? AssigneeId { get; set; }

    public TicketInput(int authorId, int equipmentId, string title, string description,
        Priority priority, int? assigneeId)
    {
        AuthorId = authorId;
        EquipmentId = equipmentId;
        Title = title;
        Description = description;
        Priority = priority;
        AssigneeId = assigneeId;
    }
}

public class Transition
{
    public Status From { get; }
    public Status To { get; }
    public DateTimeOffset ChangedAt { get; }
    public string Actor { get; }

    public Transition(Status from, Status to, DateTimeOffset changedAt, string actor)
    {
        From = from;
        To = to;
        ChangedAt = changedAt;
        Actor = actor;
    }
}

public class TicketInfo
{
    public int Id { get; }
    public TicketInput Input { get; }
    public Status Status { get; set; }
    public DateTimeOffset CreatedAt { get; }
    public string Author { get; }
    public string Equipment { get; }
    public string Executor { get; }
    public List<Transition> StatusHistory { get; }
    public List<string> Comments { get; }

    public TicketInfo(int id, TicketInput input, Status status, DateTimeOffset createdAt,
        string author, string equipment, string executor, List<Transition> statusHistory,
        List<string> comments)
    {
        Id = id;
        Input = input;
        Status = status;
        CreatedAt = createdAt;
        Author = author;
        Equipment = equipment;
        Executor = executor;
        StatusHistory = statusHistory;
        Comments = comments;
    }

    public DateTime CreatedLocal
    {
        get { return CreatedAt.LocalDateTime; }
    }

    public DateTimeOffset Deadline
    {
        get
        {
            var ticket = this;

            DateTimeOffset createdAt = ticket.CreatedAt;
            Priority priority = ticket.Input.Priority;

            DateTimeOffset deadline = SlaCalculator.CalculateSlaDeadline(createdAt, priority);

            return deadline;
        }
    }

    public DateTime DeadlineLocal
    {
        get { return Deadline.LocalDateTime; }
    }
}

public class Statistics
{
    public Dictionary<Status, int> Counts { get; }
    public double? AverageHours { get; }

    public Statistics(Dictionary<Status, int> counts, double? averageHours)
    {
        Counts = counts;
        AverageHours = averageHours;
    }
}

public interface ITicketRepository
{
    Task<List<TicketInfo>> ListAsync();
    Task<int> SaveAsync(int? id, TicketInput input);
    Task AssignAsync(int id, int employeeId);
    Task ChangeAsync(int id, Status expected, Status target, int actor);
    Task<TicketInfo> GetAsync(int id);
    Task CommentAsync(int id, int author, string content);
}

public interface IEmployeeRepository
{
    Task<List<DirectoryItem>> EmployeesAsync();
    Task SaveEmployeeAsync(DirectoryItem item);
    Task DeleteEmployeeAsync(int id);
}

public interface IEquipmentRepository
{
    Task<List<DirectoryItem>> EquipmentAsync();
    Task SaveEquipmentAsync(DirectoryItem item);
    Task DeleteEquipmentAsync(int id);
}
