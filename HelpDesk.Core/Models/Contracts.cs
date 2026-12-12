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

public record DirectoryItem(int Id, string Name, string Detail, string Department);
public record TicketInput(int AuthorId, int EquipmentId, string Title, string Description,
    Priority Priority, int? AssigneeId);
public record Transition(Status From, Status To, DateTimeOffset ChangedAt, string Actor);
public record TicketInfo(int Id, TicketInput Input, Status Status, DateTimeOffset CreatedAt,
    string Author, string Equipment, string Executor, List<Transition> StatusHistory,
    List<string> Comments)
{
    public DateTime CreatedLocal => CreatedAt.LocalDateTime;
    public DateTimeOffset Deadline => SlaCalculator.CalculateSlaDeadline(CreatedAt, Input.Priority);
    public DateTime DeadlineLocal => Deadline.LocalDateTime;
}

public record Statistics(Dictionary<Status, int> Counts, double? AverageHours);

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
