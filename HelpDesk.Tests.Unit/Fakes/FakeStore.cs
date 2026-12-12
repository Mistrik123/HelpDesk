using HelpDesk.Core;

namespace HelpDesk.Tests.Unit;

internal sealed class FakeStore
    : ITicketRepository, IEmployeeRepository, IEquipmentRepository
{
    private readonly List<TicketInfo> rows;

    public FakeStore(params TicketInfo[] initial)
    {
        rows = initial.ToList();
    }

    public Task<TicketInfo> GetAsync(int id)
    {
        var ticket = rows.FirstOrDefault(t => t.Id == id);
        if (ticket == null)
            throw new NotFoundException("Заявка не найдена.");

        return Task.FromResult(ticket);
    }

    public Task<List<TicketInfo>> ListAsync()
    {
        return Task.FromResult(rows.ToList());
    }

    public Task<int> SaveAsync(int? id, TicketInput input)
    {
        int nextId = 1;
        foreach (var row in rows)
        {
            if (row.Id >= nextId)
                nextId = row.Id + 1;
        }
        rows.Add(new TicketInfo(nextId, input, Status.New, DateTimeOffset.UnixEpoch, "", "", "", new List<Transition>(), new List<string>()));
        return Task.FromResult(nextId);
    }

    public Task ChangeAsync(int id, Status expected, Status target, int actor)
    {
        int index = rows.FindIndex(t => t.Id == id);
        if (index < 0) throw new NotFoundException("Заявка не найдена.");
        if (rows[index].Status != expected)
            throw new DomainException("Статус изменился. Обновите заявку.");
        rows[index].Status = target;
        return Task.CompletedTask;
    }

    public Task AssignAsync(int id, int employeeId)
    {
        throw new NotSupportedException();
    }

    public Task CommentAsync(int id, int author, string content)
    {
        throw new NotSupportedException();
    }

    public Task<List<DirectoryItem>> EmployeesAsync()
    {
        throw new NotSupportedException();
    }

    public Task<List<DirectoryItem>> EquipmentAsync()
    {
        throw new NotSupportedException();
    }

    public Task SaveEmployeeAsync(DirectoryItem item)
    {
        throw new NotSupportedException();
    }

    public Task SaveEquipmentAsync(DirectoryItem item)
    {
        throw new NotSupportedException();
    }

    public Task DeleteEmployeeAsync(int id)
    {
        throw new NotSupportedException();
    }

    public Task DeleteEquipmentAsync(int id)
    {
        throw new NotSupportedException();
    }

}
