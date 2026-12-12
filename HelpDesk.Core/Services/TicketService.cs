namespace HelpDesk.Core;

public static class SlaCalculator
{
    public static DateTimeOffset CalculateSlaDeadline(DateTimeOffset createdAt, Priority priority)
    {
        switch (priority)
        {
            case Priority.Critical:
                return createdAt.AddHours(4);
            case Priority.High:
                return createdAt.AddHours(8);
            case Priority.Normal:
                return createdAt.AddHours(24);
            case Priority.Low:
                return createdAt.AddHours(72);
            default:
                throw new DomainException("Неизвестный приоритет.");
        }
    }
}

public static class StatusTransitionValidator
{
    public static bool IsTransitionAllowed(Status from, Status to)
    {
        switch (from)
        {
            case Status.New:
                return to == Status.InProgress || to == Status.Cancelled;
            case Status.InProgress:
                return to == Status.Resolved || to == Status.Cancelled;
            case Status.Resolved:
                return to == Status.Closed;
            default:
                return false;
        }
    }
}

public sealed class TicketService
{
    private readonly ITicketRepository tickets;
    private readonly IEmployeeRepository employees;
    private readonly IEquipmentRepository equipment;

    public TicketService(ITicketRepository tickets, IEmployeeRepository employees,
        IEquipmentRepository equipment)
    {
        this.tickets = tickets;
        this.employees = employees;
        this.equipment = equipment;
    }

    public Task<List<TicketInfo>> ListAsync()
    {
        return tickets.ListAsync();
    }

    private static TicketInput Validate(TicketInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200)
            throw new DomainException("Заголовок должен содержать от 1 до 200 символов.");
        if (input.Description.Length > 2000)
            throw new DomainException("Описание превышает 2000 символов.");
        if (!Enum.IsDefined(input.Priority))
            throw new DomainException("Неизвестный приоритет.");
        return new TicketInput(input.AuthorId, input.EquipmentId, input.Title.Trim(),
            input.Description, input.Priority, input.AssigneeId);
    }

    public Task<int> CreateTicketAsync(TicketInput input)
    {
        return tickets.SaveAsync(null, Validate(input));
    }

    public Task<int> EditTicketAsync(int id, TicketInput input)
    {
        return tickets.SaveAsync(id, Validate(input));
    }

    public Task AssignExecutorAsync(int id, int employeeId)
    {
        return tickets.AssignAsync(id, employeeId);
    }

    public async Task ChangeStatusAsync(int id, Status target, int actor)
    {
        var ticket = await tickets.GetAsync(id);
        if (!StatusTransitionValidator.IsTransitionAllowed(ticket.Status, target))
        {
            throw new DomainException($"Недопустимый переход из {ticket.Status} в {target}.");
        }

        await tickets.ChangeAsync(id, ticket.Status, target, actor);
    }

    public Task AddCommentAsync(int id, int author, string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new DomainException("Введите текст комментария.");
        return tickets.CommentAsync(id, author, content.Trim());
    }

    public static bool IsOverdue(TicketInfo ticket, DateTimeOffset now)
    {
        bool active = ticket.Status == Status.New || ticket.Status == Status.InProgress;
        return active && now > ticket.Deadline;
    }

    public async Task<List<TicketInfo>> GetOverdueTicketsAsync(DateTimeOffset now)
    {
        var overdue = new List<TicketInfo>();
        foreach (var ticket in await ListAsync())
        {
            if (IsOverdue(ticket, now))
                overdue.Add(ticket);
        }
        return overdue;
    }

    public async Task<Statistics> GetStatisticsAsync()
    {
        var counts = new Dictionary<Status, int>();
        foreach (Status status in Enum.GetValues<Status>())
            counts[status] = 0;

        var durations = new List<double>();
        foreach (var ticket in await ListAsync())
        {
            counts[ticket.Status]++;
            var resolution = ticket.StatusHistory.FirstOrDefault(h => h.To == Status.Resolved);
            if (resolution != null)
                durations.Add((resolution.ChangedAt - ticket.CreatedAt).TotalHours);
        }
        double? average = null;
        if (durations.Count > 0)
            average = durations.Average();

        return new Statistics(counts, average);
    }

    public Task<List<DirectoryItem>> EmployeesAsync()
    {
        return employees.EmployeesAsync();
    }

    public Task<List<DirectoryItem>> EquipmentAsync()
    {
        return equipment.EquipmentAsync();
    }

    public Task SoftDeleteEmployeeAsync(int id)
    {
        return employees.DeleteEmployeeAsync(id);
    }

    public Task SoftDeleteEquipmentAsync(int id)
    {
        return equipment.DeleteEquipmentAsync(id);
    }

    public Task SaveItemAsync(bool isEmployee, DirectoryItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Detail)
            || string.IsNullOrWhiteSpace(item.Department))
            throw new DomainException("Заполните все поля справочника.");
        if (isEmployee)
            return employees.SaveEmployeeAsync(item);

        return equipment.SaveEquipmentAsync(item);
    }
}
