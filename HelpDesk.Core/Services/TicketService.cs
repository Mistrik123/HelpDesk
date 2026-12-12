namespace HelpDesk.Core;

public static class SlaCalculator
{
    public static DateTimeOffset CalculateSlaDeadline(DateTimeOffset createdAt, Priority priority)
    {
        int hours = priority switch
        {
            Priority.Critical => 4,
            Priority.High => 8,
            Priority.Normal => 24,
            Priority.Low => 72,
            _ => throw new DomainException("Неизвестный приоритет.")
        };
        return createdAt.AddHours(hours);
    }
}

public static class StatusTransitionValidator
{
    public static bool IsTransitionAllowed(Status from, Status to) => (from, to) switch
    {
        (Status.New, Status.InProgress or Status.Cancelled) => true,
        (Status.InProgress, Status.Resolved or Status.Cancelled) => true,
        (Status.Resolved, Status.Closed) => true,
        _ => false
    };
}

public sealed class TicketService(ITicketRepository tickets, IEmployeeRepository employees,
    IEquipmentRepository equipment)
{
    public Task<List<TicketInfo>> ListAsync() => tickets.ListAsync();

    private static TicketInput Validate(TicketInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200)
            throw new DomainException("Заголовок должен содержать от 1 до 200 символов.");
        if (input.Description.Length > 2000)
            throw new DomainException("Описание превышает 2000 символов.");
        if (!Enum.IsDefined(input.Priority))
            throw new DomainException("Неизвестный приоритет.");
        return input with { Title = input.Title.Trim() };
    }

    public Task<int> CreateTicketAsync(TicketInput input) => tickets.SaveAsync(null, Validate(input));
    public Task<int> EditTicketAsync(int id, TicketInput input) => tickets.SaveAsync(id, Validate(input));
    public Task AssignExecutorAsync(int id, int employeeId) => tickets.AssignAsync(id, employeeId);

    public Task ChangeStatusAsync(int id, Status target, int actor)
    {
        return tickets.ChangeAsync(id, target, actor, ticket =>
        {
            if (!StatusTransitionValidator.IsTransitionAllowed(ticket.Status, target))
                throw new DomainException($"Недопустимый переход из {ticket.Status} в {target}.");
        });
    }

    public Task AddCommentAsync(int id, int author, string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new DomainException("Введите текст комментария.");
        return tickets.CommentAsync(id, author, content.Trim());
    }

    public static bool IsOverdue(TicketInfo ticket, DateTimeOffset now) =>
        ticket.Status is Status.New or Status.InProgress && now > ticket.Deadline;

    public async Task<List<TicketInfo>> GetOverdueTicketsAsync(DateTimeOffset now) =>
        (await ListAsync()).Where(t => IsOverdue(t, now)).ToList();

    public async Task<Statistics> GetStatisticsAsync()
    {
        var counts = Enum.GetValues<Status>().ToDictionary(status => status, _ => 0);
        var durations = new List<double>();
        foreach (var ticket in await ListAsync())
        {
            counts[ticket.Status]++;
            var resolution = ticket.StatusHistory.FirstOrDefault(h => h.To == Status.Resolved);
            if (resolution != null)
                durations.Add((resolution.ChangedAt - ticket.CreatedAt).TotalHours);
        }
        return new Statistics(counts, durations.Count == 0 ? null : durations.Average());
    }

    public Task<List<DirectoryItem>> EmployeesAsync() => employees.EmployeesAsync();
    public Task<List<DirectoryItem>> EquipmentAsync() => equipment.EquipmentAsync();
    public Task SoftDeleteEmployeeAsync(int id) => employees.DeleteEmployeeAsync(id);
    public Task SoftDeleteEquipmentAsync(int id) => equipment.DeleteEquipmentAsync(id);

    public Task SaveItemAsync(bool isEmployee, DirectoryItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Detail)
            || string.IsNullOrWhiteSpace(item.Department))
            throw new DomainException("Заполните все поля справочника.");
        return isEmployee ? employees.SaveEmployeeAsync(item) : equipment.SaveEquipmentAsync(item);
    }
}
