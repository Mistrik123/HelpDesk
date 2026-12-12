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
    private List<TicketInfo> rows = [];
    private List<DirectoryItem> people = [];
    private List<DirectoryItem> devices = [];
    private int? currentId;
    private bool IsEmployee => Kind.SelectedIndex == 0;

    public MainWindow() => InitializeComponent();

    protected override void OnClosed(EventArgs e)
    {
        source?.Dispose();
        logs.Dispose();
        base.OnClosed(e);
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        FilterStatus.ItemsSource = Enum.GetValues<Status>();
        FilterPriority.ItemsSource = Urgency.ItemsSource = Enum.GetValues<Priority>();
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
            var message = ex.GetBaseException() switch
            {
                DomainException or NotFoundException => ex.GetBaseException().Message,
                PostgresException { SqlState: "23505" } => "Такой инвентарный номер уже существует.",
                PostgresException { SqlState: "40001" } => "Данные изменились. Обновите список и повторите действие.",
                _ => "Проверьте PostgreSQL, файл настроек и наличие таблиц. Подробности в окне вывода."
            };
            System.Diagnostics.Debug.WriteLine(ex.GetBaseException().GetType().Name + Environment.NewLine + ex.StackTrace);
            Notice.Text = message;
            MessageBox.Show(this, message, "HelpDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private static int? SelectedId(ComboBox box) => (box.SelectedItem as DirectoryItem)?.Id;
    private static int Required(ComboBox box, string message) =>
        SelectedId(box) is int id && id > 0 ? id : throw new DomainException(message);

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

    private async void Refresh(object sender, RoutedEventArgs e) => await Run(ConnectAsync);

    private void ApplyFilters()
    {
        var items = rows.Where(t =>
            (FilterStatus.SelectedItem is not Status status || t.Status == status) &&
            (FilterPriority.SelectedItem is not Priority priority || t.Input.Priority == priority) &&
            (SelectedId(FilterPerson) is not int id || t.Input.AssigneeId == id) &&
            (FromDate.SelectedDate is not DateTime start || t.CreatedLocal.Date >= start.Date) &&
            (ToDate.SelectedDate is not DateTime end || t.CreatedLocal.Date <= end.Date)).ToList();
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
    }

    private void NewTicket(object sender, RoutedEventArgs e) => ShowTicket(null);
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
        bool sameTicket = ticket != null && currentId == ticket.Id;
        currentId = ticket?.Id;
        Card.IsEnabled = true;
        Pages.SelectedItem = Card;
        CardTitle.Text = ticket == null ? "Новая заявка" :
            $"Заявка №{ticket.Id} · {ticket.Status} · срок {ticket.DeadlineLocal:g}";
        Subject.Text = ticket?.Input.Title ?? "";
        DescriptionBox.Text = ticket?.Input.Description ?? "";
        Urgency.SelectedItem = ticket?.Input.Priority ?? Priority.Normal;
        Fill(Author, people, ticket?.Input.AuthorId);
        Fill(Device, devices, ticket?.Input.EquipmentId);
        Fill(Executor, [new(0, "Не назначен", "", ""), .. people], ticket?.Input.AssigneeId ?? 0);
        Fill(Actor, people, sameTicket ? SelectedId(Actor) : null);
        Note.Clear();
        Actions.Visibility = ticket == null ? Visibility.Collapsed : Visibility.Visible;
        if (ticket == null) return;
        TargetStatus.ItemsSource = Enum.GetValues<Status>()
            .Where(s => StatusTransitionValidator.IsTransitionAllowed(ticket.Status, s)).ToList();
        TargetStatus.SelectedIndex = -1;
        History.ItemsSource = ticket.StatusHistory.Select(h =>
            $"{h.ChangedAt.LocalDateTime:g} · {h.From} → {h.To} · {h.Actor}");
        Notes.ItemsSource = ticket.Comments;
    }

    private async void SaveTicket(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var input = new TicketInput(Required(Author, "Выберите автора."), Required(Device, "Выберите оборудование."),
            Subject.Text, DescriptionBox.Text, (Priority)Urgency.SelectedItem,
            SelectedId(Executor) is int id && id > 0 ? id : null);
        currentId = currentId.HasValue ? await service.EditTicketAsync(currentId.Value, input)
            : await service.CreateTicketAsync(input);
        await ReloadAsync();
    });

    private int ActorId() => Required(Actor, "Выберите сотрудника, который выполняет действие.");

    private async void ChangeStatus(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        if (TargetStatus.SelectedItem is not Status target)
            throw new DomainException(TargetStatus.Items.Count == 0 ? "Недопустимый переход. Статус конечный." : "Выберите статус.");
        await service.ChangeStatusAsync(currentId!.Value, target, ActorId());
        await ReloadAsync();
    });

    private async void Assign(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        await service.AssignExecutorAsync(currentId!.Value, Required(Executor, "Выберите исполнителя."));
        await ReloadAsync();
    });

    private async void Comment(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        await service.AddCommentAsync(currentId!.Value, ActorId(), Note.Text);
        await ReloadAsync();
    });

    private void SwitchKind(object sender, SelectionChangedEventArgs e) => ShowEntries();

    private void ShowEntries()
    {
        NameLabel.Text = IsEmployee ? "ФИО" : "Наименование";
        DetailLabel.Text = IsEmployee ? "Должность" : "Инвентарный номер";
        Entries.ItemsSource = IsEmployee ? people : devices;
        ClearFields();
    }

    private void ClearFields()
    {
        Entries.SelectedIndex = -1;
        EntryName.Clear();
        EntryDetail.Clear();
        Department.Clear();
    }

    private void ClearEntry(object sender, RoutedEventArgs e) => ClearFields();

    private void SelectEntry(object sender, SelectionChangedEventArgs e)
    {
        if (Entries.SelectedItem is not DirectoryItem item) return;
        EntryName.Text = item.Name;
        EntryDetail.Text = item.Detail;
        Department.Text = item.Department;
    }

    private async void SaveEntry(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var item = new DirectoryItem((Entries.SelectedItem as DirectoryItem)?.Id ?? 0,
            EntryName.Text.Trim(), EntryDetail.Text.Trim(), Department.Text.Trim());
        await service.SaveItemAsync(IsEmployee, item);
        await ReloadAsync();
    });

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

    private async void Report(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var report = await service.GetStatisticsAsync();
        var average = report.AverageHours?.ToString("F2") ?? "нет данных";
        Summary.Text = string.Join("     ", report.Counts.Select(pair => $"{pair.Key}: {pair.Value}"))
            + $"\nСреднее время решения (ч): {average}";
        Late.ItemsSource = await service.GetOverdueTicketsAsync(DateTimeOffset.UtcNow);
    });
}
