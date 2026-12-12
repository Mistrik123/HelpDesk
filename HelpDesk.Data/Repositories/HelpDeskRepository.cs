using System.Data;
using HelpDesk.Core;
using HelpDesk.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk.Data.Repositories;

public sealed class HelpDeskRepository
    : ITicketRepository, IEmployeeRepository, IEquipmentRepository
{
    private readonly DbContextOptions<HelpDeskContext> options;

    public HelpDeskRepository(DbContextOptions<HelpDeskContext> options)
    {
        this.options = options;
    }

    // При ошибке транзакция откатится при освобождении ресурсов.
    private async Task WriteAsync(Func<HelpDeskContext, Task> edit)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await edit(db);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static IQueryable<Ticket> Details(HelpDeskContext db) => db.Tickets
        .Include(t => t.Author).Include(t => t.Assignee).Include(t => t.Equipment)
        .Include(t => t.TicketStatusHistories).ThenInclude(h => h.ChangedByNavigation)
        .Include(t => t.Comments).ThenInclude(c => c.Author)
        .AsSingleQuery();

    private static TicketInfo Map(Ticket t)
    {
        var input = new TicketInput(t.AuthorId, t.EquipmentId, t.Title, t.Description,
            Enum.Parse<Priority>(t.Priority), t.AssigneeId);
        var history = t.TicketStatusHistories.OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new Transition(Enum.Parse<Status>(h.FromStatus), Enum.Parse<Status>(h.ToStatus),
                h.ChangedAt, h.ChangedByNavigation.FullName)).ToList();
        var comments = t.Comments.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Select(c => $"{c.CreatedAt.LocalDateTime:g} · {c.Author.FullName} — {c.Content}").ToList();
        return new TicketInfo(t.Id, input, Enum.Parse<Status>(t.Status), t.CreatedAt,
            t.Author.FullName, t.Equipment.Name, t.Assignee?.FullName ?? "Не назначен", history, comments);
    }

    public async Task<List<TicketInfo>> ListAsync()
    {
        await using var db = new HelpDeskContext(options);
        var rows = await Details(db).AsNoTracking().OrderByDescending(t => t.Id).ToListAsync();
        return rows.Select(Map).ToList();
    }

    private static async Task<Employee> EmployeeAsync(HelpDeskContext db, int id) =>
        await db.Employees.SingleOrDefaultAsync(e => e.Id == id && !e.IsDeleted)
        ?? throw new NotFoundException("Сотрудник не найден или удалён.");

    private static async Task<Equipment> DeviceAsync(HelpDeskContext db, int id) =>
        await db.Equipment.SingleOrDefaultAsync(e => e.Id == id && !e.IsDeleted)
        ?? throw new NotFoundException("Оборудование не найдено или удалено.");

    private static async Task<Ticket> FindAsync(HelpDeskContext db, int id) =>
        await db.Tickets.SingleOrDefaultAsync(t => t.Id == id)
        ?? throw new NotFoundException("Заявка не найдена.");

    public async Task<int> SaveAsync(int? id, TicketInput input)
    {
        Ticket ticket = new();
        await WriteAsync(async db =>
        {
            if (id.HasValue)
                ticket = await FindAsync(db, id.Value);
            else
                db.Tickets.Add(ticket);

            if (!id.HasValue || ticket.AuthorId != input.AuthorId)
                await EmployeeAsync(db, input.AuthorId);
            if (!id.HasValue || ticket.EquipmentId != input.EquipmentId)
                await DeviceAsync(db, input.EquipmentId);
            if (input.AssigneeId.HasValue && ticket.AssigneeId != input.AssigneeId)
                await EmployeeAsync(db, input.AssigneeId.Value);

            ticket.AuthorId = input.AuthorId;
            ticket.EquipmentId = input.EquipmentId;
            ticket.Title = input.Title;
            ticket.Description = input.Description;
            ticket.Priority = input.Priority.ToString();
            ticket.AssigneeId = input.AssigneeId;
        });
        return ticket.Id;
    }

    public async Task AssignAsync(int id, int employeeId)
    {
        await WriteAsync(async db =>
        {
            await EmployeeAsync(db, employeeId);
            var ticket = await FindAsync(db, id);
            ticket.AssigneeId = employeeId;
        });
    }

    public async Task<TicketInfo> GetAsync(int id)
    {
        await using var db = new HelpDeskContext(options);
        var ticket = await Details(db).SingleOrDefaultAsync(t => t.Id == id);
        if (ticket == null)
            throw new NotFoundException("Заявка не найдена.");

        return Map(ticket);
    }

    public async Task ChangeAsync(int id, Status expected, Status target, int actor)
    {
        await WriteAsync(async db =>
        {
            var ticket = await FindAsync(db, id);
            // Между проверкой и записью заявку мог изменить другой сотрудник.
            if (ticket.Status != expected.ToString())
                throw new DomainException("Статус изменился. Обновите заявку.");

            await EmployeeAsync(db, actor);
            db.TicketStatusHistories.Add(new TicketStatusHistory
            {
                TicketId = id, FromStatus = ticket.Status,
                ToStatus = target.ToString(), ChangedBy = actor
            });
            ticket.Status = target.ToString();
        });
    }

    public async Task CommentAsync(int id, int author, string content)
    {
        await WriteAsync(async db =>
        {
            await FindAsync(db, id);
            await EmployeeAsync(db, author);
            db.Comments.Add(new Comment { TicketId = id, AuthorId = author, Content = content });
        });
    }

    public async Task<List<DirectoryItem>> EmployeesAsync()
    {
        await using var db = new HelpDeskContext(options);
        return await db.Employees.Where(e => !e.IsDeleted).OrderBy(e => e.FullName)
            .Select(e => new DirectoryItem(e.Id, e.FullName, e.Position, e.Department)).ToListAsync();
    }

    public async Task<List<DirectoryItem>> EquipmentAsync()
    {
        await using var db = new HelpDeskContext(options);
        return await db.Equipment.Where(e => !e.IsDeleted).OrderBy(e => e.Name)
            .Select(e => new DirectoryItem(e.Id, e.Name, e.InventoryNumber, e.Department)).ToListAsync();
    }

    public async Task SaveEmployeeAsync(DirectoryItem item)
    {
        await WriteAsync(async db =>
        {
            var row = item.Id == 0 ? new Employee() : await EmployeeAsync(db, item.Id);
            if (item.Id == 0) db.Employees.Add(row);
            row.FullName = item.Name;
            row.Position = item.Detail;
            row.Department = item.Department;
        });
    }

    public async Task SaveEquipmentAsync(DirectoryItem item)
    {
        await WriteAsync(async db =>
        {
            var row = item.Id == 0 ? new Equipment() : await DeviceAsync(db, item.Id);
            if (item.Id == 0) db.Equipment.Add(row);
            row.Name = item.Name;
            row.InventoryNumber = item.Detail;
            row.Department = item.Department;
        });
    }

    public async Task DeleteEmployeeAsync(int id)
    {
        await WriteAsync(async db =>
        {
            var employee = await EmployeeAsync(db, id);
            if (await db.Tickets.AnyAsync(t => t.AssigneeId == id &&
                t.Status != "Closed" && t.Status != "Cancelled"))
                throw new DomainException("У сотрудника есть незакрытые заявки.");
            employee.IsDeleted = true;
        });
    }

    public async Task DeleteEquipmentAsync(int id)
    {
        await WriteAsync(async db =>
        {
            var device = await DeviceAsync(db, id);
            device.IsDeleted = true;
        });
    }
}
