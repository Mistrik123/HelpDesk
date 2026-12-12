using HelpDesk.Core;

namespace HelpDesk.Tests.Unit;

internal sealed class FakeStore(params TicketInfo[] initial)
    : ITicketRepository, IEmployeeRepository, IEquipmentRepository
{
    private readonly List<TicketInfo> rows = initial.ToList();

    public Task<List<TicketInfo>> ListAsync() => Task.FromResult(rows.ToList());

    public Task<int> SaveAsync(int? id, TicketInput input)
    {
        int nextId = rows.Select(t => t.Id).DefaultIfEmpty().Max() + 1;
        rows.Add(new TicketInfo(nextId, input, Status.New, DateTimeOffset.UnixEpoch, "", "", "", [], []));
        return Task.FromResult(nextId);
    }

    public Task ChangeAsync(int id, Status target, int actor, Action<TicketInfo> validate)
    {
        int index = rows.FindIndex(t => t.Id == id);
        if (index < 0) throw new NotFoundException("Заявка не найдена.");
        validate(rows[index]);
        rows[index] = rows[index] with { Status = target };
        return Task.CompletedTask;
    }

    public Task AssignAsync(int id, int employeeId) => throw new NotSupportedException();
    public Task CommentAsync(int id, int author, string content) => throw new NotSupportedException();
    public Task<List<DirectoryItem>> EmployeesAsync() => throw new NotSupportedException();
    public Task<List<DirectoryItem>> EquipmentAsync() => throw new NotSupportedException();
    public Task SaveEmployeeAsync(DirectoryItem item) => throw new NotSupportedException();
    public Task SaveEquipmentAsync(DirectoryItem item) => throw new NotSupportedException();
    public Task DeleteEmployeeAsync(int id) => throw new NotSupportedException();
    public Task DeleteEquipmentAsync(int id) => throw new NotSupportedException();
}
