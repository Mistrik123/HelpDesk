using System.Windows;
using System.Windows.Controls;
using HelpDesk.Core;
using HelpDesk.Data.Models;
using HelpDesk.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HelpDesk.UI;

public partial class MainWindow : Window
{
    private readonly ILoggerFactory logs = LoggerFactory.Create(builder =>
        builder.SetMinimumLevel(LogLevel.Information).AddDebug());
    private NpgsqlDataSource? source;
    private TicketService service = null!;
    private List<TicketInfo> rows = new List<TicketInfo>();
    private List<DirectoryItem> people = new List<DirectoryItem>();
    private List<DirectoryItem> devices = new List<DirectoryItem>();
    private int? currentId;
    private bool IsEmployee
    {
        get { return Kind.SelectedIndex == 0; }
    }

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnClosed(EventArgs e)
    {
        source?.Dispose();
        logs.Dispose();
        base.OnClosed(e);
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        FilterStatus.ItemsSource = Enum.GetValues<Status>();
        FilterPriority.ItemsSource = Enum.GetValues<Priority>();
        Urgency.ItemsSource = Enum.GetValues<Priority>();
        Kind.SelectedIndex = 0;
        await Run(ConnectAsync);
    }

    private async Task ConnectAsync()
    {
        if (source == null)
        {
            var config = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.Development.json", optional: true).Build();
            var connection = config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connection))
                throw new DomainException("Укажите ConnectionStrings.DefaultConnection в HelpDesk.UI/appsettings.Development.json и пересоберите проект.");
            source = new NpgsqlDataSourceBuilder(connection).UseLoggerFactory(logs).Build();
            var options = new DbContextOptionsBuilder<HelpDeskContext>().UseNpgsql(source).Options;
            var repository = new HelpDeskRepository(options);
            service = new TicketService(repository, repository, repository);
        }
        await ReloadAsync();
    }

    // На время запроса блокируем повторное нажатие и показываем ошибки в одном месте.
    private async Task Run(Func<Task> action)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        Notice.Text = "Выполняется запрос…";
        try
        {
            await action();
            Notice.Text = $"Данные загружены · {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            var error = ex.GetBaseException();
            string message = "Проверьте PostgreSQL, файл настроек и наличие таблиц.";

            if (error is DomainException || error is NotFoundException)
                message = error.Message;
            else if (error is PostgresException postgres)
            {
                if (postgres.SqlState == "23505")
                    message = "Такой инвентарный номер уже существует.";
                else if (postgres.SqlState == "40001")
                    message = "Данные изменились. Обновите список и повторите действие.";
            }
            System.Diagnostics.Debug.WriteLine(ex.GetBaseException().GetType().Name + Environment.NewLine + ex.StackTrace);
            Notice.Text = message;
            MessageBox.Show(this, message, "HelpDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private static int? SelectedId(ComboBox box)
    {
        var item = box.SelectedItem as DirectoryItem;
        if (item == null)
            return null;

        return item.Id;
    }

    private static int Required(ComboBox box, string message)
    {
        int? id = SelectedId(box);
        if (!id.HasValue || id.Value <= 0)
            throw new DomainException(message);

        return id.Value;
    }

    private static void Fill(ComboBox box, List<DirectoryItem> items, int? id)
    {
        box.ItemsSource = items;
        box.SelectedItem = items.FirstOrDefault(item => item.Id == id);
    }

    private async Task ReloadAsync()
    {
        rows = await service.ListAsync();
        people = await service.EmployeesAsync();
        devices = await service.EquipmentAsync();
        Fill(FilterPerson, people, SelectedId(FilterPerson));
        ShowEntries();
        ApplyFilters();
        Summary.Text = "";
        Late.ItemsSource = null;
        if (currentId.HasValue && Pages.SelectedItem == Card)
            ShowTicket(rows.FirstOrDefault(t => t.Id == currentId));
        else if (Pages.SelectedItem != Card)
            Card.IsEnabled = false;
        else
            ShowTicket(null);
        Pages.IsEnabled = true;
    }

    private async void Refresh(object sender, RoutedEventArgs e)
    {
        await Run(ConnectAsync);
    }

    private void ApplyFilters()
    {
        var items = new List<TicketInfo>();
        int? employeeId = SelectedId(FilterPerson);
        DateTime? start = FromDate.SelectedDate;
        DateTime? end = ToDate.SelectedDate;

        foreach (var ticket in rows)
        {
            if (FilterStatus.SelectedItem is Status status && ticket.Status != status)
                continue;

            if (FilterPriority.SelectedItem is Priority priority && ticket.Input.Priority != priority)
                continue;

            if (employeeId.HasValue && ticket.Input.AssigneeId != employeeId)
                continue;

            DateTime created = ticket.CreatedLocal.Date;
            if (start.HasValue && created < start.Value.Date)
                continue;

            if (end.HasValue && created > end.Value.Date)
                continue;

            items.Add(ticket);
        }

        Tickets.ItemsSource = items;
        CountLabel.Text = $"Показано {items.Count} из {rows.Count}";
    }

    private void Filter(object sender, RoutedEventArgs e)
    {
        if (FromDate.SelectedDate > ToDate.SelectedDate)
        {
            Notice.Text = "Начало периода должно быть раньше окончания или совпадать с ним.";
            return;
        }
        ApplyFilters();
    }

    private void Reset(object sender, RoutedEventArgs e)
    {
        FilterStatus.SelectedIndex = FilterPriority.SelectedIndex = FilterPerson.SelectedIndex = -1;
        FromDate.SelectedDate = ToDate.SelectedDate = null;
        ApplyFilters();
        Notice.Text = "";
    }

    private void NewTicket(object sender, RoutedEventArgs e)
    {
        ShowTicket(null);
    }

    private void EditTicket(object sender, RoutedEventArgs e)
    {
        if (Tickets.SelectedItem is TicketInfo ticket) ShowTicket(ticket);
        else Notice.Text = "Выберите заявку в таблице.";
    }

    private void OpenDetails(object sender, RoutedEventArgs e)
    {
        EditTicket(sender, e);
        if (Pages.SelectedItem == Card) Actor.Focus();
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        Pages.SelectedIndex = 0;
        Card.IsEnabled = false;
    }

    private void ShowTicket(TicketInfo? ticket)
    {
        Card.IsEnabled = true;
        Pages.SelectedItem = Card;
        Note.Clear();

        var executors = new List<DirectoryItem>(people);
        executors.Insert(0, new DirectoryItem(0, "Не назначен", "", ""));

        if (ticket == null)
        {
            currentId = null;
            CardTitle.Text = "Новая заявка";
            Subject.Clear();
            DescriptionBox.Clear();
            Urgency.SelectedItem = Priority.Normal;
            Fill(Author, people, null);
            Fill(Device, devices, null);
            Fill(Executor, executors, 0);
            Fill(Actor, people, null);
            Actions.Visibility = Visibility.Collapsed;
            return;
        }

        int? actorId = null;
        if (currentId == ticket.Id)
            actorId = SelectedId(Actor);

        currentId = ticket.Id;
        CardTitle.Text = $"Заявка №{ticket.Id} · {ticket.Status} · срок {ticket.DeadlineLocal:g}";
        Subject.Text = ticket.Input.Title;
        DescriptionBox.Text = ticket.Input.Description;
        Urgency.SelectedItem = ticket.Input.Priority;
        Fill(Author, people, ticket.Input.AuthorId);
        Fill(Device, devices, ticket.Input.EquipmentId);
        Fill(Executor, executors, ticket.Input.AssigneeId ?? 0);
        Fill(Actor, people, actorId);
        Actions.Visibility = Visibility.Visible;

        var allowed = new List<Status>();
        foreach (Status status in Enum.GetValues<Status>())
        {
            if (StatusTransitionValidator.IsTransitionAllowed(ticket.Status, status))
                allowed.Add(status);
        }
        TargetStatus.ItemsSource = allowed;
        TargetStatus.SelectedIndex = -1;

        var history = new List<string>();
        foreach (var change in ticket.StatusHistory)
        {
            history.Add($"{change.ChangedAt.LocalDateTime:g} · {change.From} → {change.To} · {change.Actor}");
        }
        History.ItemsSource = history;
        Notes.ItemsSource = ticket.Comments;
    }

    private async void SaveTicket(object sender, RoutedEventArgs e)
    {
        await Run(SaveTicketAsync);
    }

    private async Task SaveTicketAsync()
    {
        int authorId = Required(Author, "Выберите автора.");
        int equipmentId = Required(Device, "Выберите оборудование.");
        int? executorId = SelectedId(Executor);
        if (executorId == 0)
            executorId = null;

        var input = new TicketInput(authorId, equipmentId, Subject.Text, DescriptionBox.Text,
            (Priority)Urgency.SelectedItem, executorId);

        if (currentId.HasValue)
            await service.EditTicketAsync(currentId.Value, input);
        else
            currentId = await service.CreateTicketAsync(input);

        await ReloadAsync();
    }

    private int CurrentTicketId()
    {
        if (!currentId.HasValue)
            throw new DomainException("Сначала сохраните заявку.");

        return currentId.Value;
    }

    private int ActorId()
    {
        return Required(Actor, "Выберите сотрудника, который выполняет действие.");
    }

    private async void ChangeStatus(object sender, RoutedEventArgs e)
    {
        await Run(ChangeStatusAsync);
    }

    private async Task ChangeStatusAsync()
    {
        if (TargetStatus.Items.Count == 0)
            throw new DomainException("Недопустимый переход. Статус конечный.");

        if (TargetStatus.SelectedItem is not Status target)
            throw new DomainException("Выберите статус.");

        await service.ChangeStatusAsync(CurrentTicketId(), target, ActorId());
        await ReloadAsync();
    }

    private async void Assign(object sender, RoutedEventArgs e)
    {
        await Run(AssignAsync);
    }

    private async Task AssignAsync()
    {
        await service.AssignExecutorAsync(CurrentTicketId(), Required(Executor, "Выберите исполнителя."));
        await ReloadAsync();
    }

    private async void Comment(object sender, RoutedEventArgs e)
    {
        await Run(CommentAsync);
    }

    private async Task CommentAsync()
    {
        await service.AddCommentAsync(CurrentTicketId(), ActorId(), Note.Text);
        await ReloadAsync();
    }

    private void SwitchKind(object sender, SelectionChangedEventArgs e)
    {
        ShowEntries();
    }

    private void ShowEntries()
    {
        if (IsEmployee)
        {
            NameLabel.Text = "ФИО";
            DetailLabel.Text = "Должность";
            Entries.ItemsSource = people;
        }
        else
        {
            NameLabel.Text = "Наименование";
            DetailLabel.Text = "Инвентарный номер";
            Entries.ItemsSource = devices;
        }
        ClearFields();
    }

    private void ClearFields()
    {
        Entries.SelectedIndex = -1;
        EntryName.Clear();
        EntryDetail.Clear();
        Department.Clear();
    }

    private void ClearEntry(object sender, RoutedEventArgs e)
    {
        ClearFields();
    }

    private void SelectEntry(object sender, SelectionChangedEventArgs e)
    {
        if (Entries.SelectedItem is not DirectoryItem item) return;
        EntryName.Text = item.Name;
        EntryDetail.Text = item.Detail;
        Department.Text = item.Department;
    }

    private async void SaveEntry(object sender, RoutedEventArgs e)
    {
        await Run(SaveEntryAsync);
    }

    private async Task SaveEntryAsync()
    {
        int id = 0;
        if (Entries.SelectedItem is DirectoryItem selected)
            id = selected.Id;

        var item = new DirectoryItem(id,
            EntryName.Text.Trim(), EntryDetail.Text.Trim(), Department.Text.Trim());
        await service.SaveItemAsync(IsEmployee, item);
        await ReloadAsync();
    }

    private async void DeleteEntry(object sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is not DirectoryItem item)
        {
            Notice.Text = "Выберите запись.";
            return;
        }
        if (MessageBox.Show(this, $"Скрыть запись «{item.Name}»?", "Справочник",
            MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        await Run(async () =>
        {
            if (IsEmployee) await service.SoftDeleteEmployeeAsync(item.Id);
            else await service.SoftDeleteEquipmentAsync(item.Id);
            await ReloadAsync();
        });
    }

    private async void Report(object sender, RoutedEventArgs e)
    {
        await Run(ReportAsync);
    }

    private async Task ReportAsync()
    {
        var report = await service.GetStatisticsAsync();
        var totals = new List<string>();
        foreach (var pair in report.Counts)
            totals.Add($"{pair.Key}: {pair.Value}");

        string average = "нет данных";
        if (report.AverageHours.HasValue)
            average = report.AverageHours.Value.ToString("F2");

        Summary.Text = string.Join("     ", totals) + $"\nСреднее время решения (ч): {average}";
        Late.ItemsSource = await service.GetOverdueTicketsAsync(DateTimeOffset.UtcNow);
    }
}
