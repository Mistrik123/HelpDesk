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

    private static IQueryable<Ticket> Details(HelpDeskContext db)
    {
        return db.Tickets
            .Include(t => t.Author)
            .Include(t => t.Assignee)
            .Include(t => t.Equipment)
            .Include(t => t.TicketStatusHistories)
                .ThenInclude(h => h.ChangedByNavigation)
            .Include(t => t.Comments)
                .ThenInclude(c => c.Author)
            .AsSingleQuery();
    }

    // Собираем данные из связанных таблиц для карточки заявки.
    private static TicketInfo Map(Ticket t)
    {
        var input = new TicketInput(t.AuthorId, t.EquipmentId, t.Title, t.Description,
            Enum.Parse<Priority>(t.Priority), t.AssigneeId);
        var history = new List<Transition>();
        foreach (var change in t.TicketStatusHistories.OrderBy(h => h.ChangedAt).ThenBy(h => h.Id))
        {
            var from = Enum.Parse<Status>(change.FromStatus);
            var to = Enum.Parse<Status>(change.ToStatus);
            history.Add(new Transition(from, to, change.ChangedAt, change.ChangedByNavigation.FullName));
        }

        var comments = new List<string>();
        foreach (var comment in t.Comments.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id))
        {
            comments.Add($"{comment.CreatedAt.LocalDateTime:g} · {comment.Author.FullName} — {comment.Content}");
        }

        string executor = "Не назначен";
        if (t.Assignee != null)
            executor = t.Assignee.FullName;

        return new TicketInfo(t.Id, input, Enum.Parse<Status>(t.Status), t.CreatedAt,
            t.Author.FullName, t.Equipment.Name, executor, history, comments);
    }

    public async Task<List<TicketInfo>> ListAsync()
    {
        await using var db = new HelpDeskContext(options);
        var rows = await Details(db).AsNoTracking().OrderByDescending(t => t.Id).ToListAsync();
        return rows.Select(Map).ToList();
    }

    private static async Task<Employee> EmployeeAsync(HelpDeskContext db, int id)
    {
        var item = await db.Employees.SingleOrDefaultAsync(e => e.Id == id && !e.IsDeleted);
        if (item == null)
            throw new NotFoundException("Сотрудник не найден или удалён.");

        return item;
    }

    private static async Task<Equipment> DeviceAsync(HelpDeskContext db, int id)
    {
        var item = await db.Equipment.SingleOrDefaultAsync(e => e.Id == id && !e.IsDeleted);
        if (item == null)
            throw new NotFoundException("Оборудование не найдено или удалено.");

        return item;
    }

    private static async Task<Ticket> FindAsync(HelpDeskContext db, int id)
    {
        var item = await db.Tickets.SingleOrDefaultAsync(t => t.Id == id);
        if (item == null)
            throw new NotFoundException("Заявка не найдена.");

        return item;
    }

    public async Task<int> SaveAsync(int? id, TicketInput input)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        Ticket ticket;
        if (id.HasValue)
        {
            ticket = await FindAsync(db, id.Value);
        }
        else
        {
            ticket = new Ticket();
            db.Tickets.Add(ticket);
        }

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

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return ticket.Id;
    }

    public async Task AssignAsync(int id, int employeeId)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        await EmployeeAsync(db, employeeId);
        var ticket = await FindAsync(db, id);
        ticket.AssigneeId = employeeId;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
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
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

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

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task CommentAsync(int id, int author, string content)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        await FindAsync(db, id);
        await EmployeeAsync(db, author);
        db.Comments.Add(new Comment { TicketId = id, AuthorId = author, Content = content });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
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
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        Employee row;
        if (item.Id == 0)
        {
            row = new Employee();
            db.Employees.Add(row);
        }
        else
        {
            row = await EmployeeAsync(db, item.Id);
        }

        row.FullName = item.Name;
        row.Position = item.Detail;
        row.Department = item.Department;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task SaveEquipmentAsync(DirectoryItem item)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        Equipment row;
        if (item.Id == 0)
        {
            row = new Equipment();
            db.Equipment.Add(row);
        }
        else
        {
            row = await DeviceAsync(db, item.Id);
        }

        row.Name = item.Name;
        row.InventoryNumber = item.Detail;
        row.Department = item.Department;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DeleteEmployeeAsync(int id)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var employee = await EmployeeAsync(db, id);
        if (await db.Tickets.AnyAsync(t => t.AssigneeId == id &&
            t.Status != "Closed" && t.Status != "Cancelled"))
            throw new DomainException("У сотрудника есть незакрытые заявки.");
        employee.IsDeleted = true;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DeleteEquipmentAsync(int id)
    {
        await using var db = new HelpDeskContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var device = await DeviceAsync(db, id);
        device.IsDeleted = true;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
