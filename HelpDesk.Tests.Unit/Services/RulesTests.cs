using HelpDesk.Core;

namespace HelpDesk.Tests.Unit;

public class SlaCalculatorTests
{
    private static readonly DateTimeOffset Start = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Priority.Critical, 4)]
    [InlineData(Priority.High, 8)]
    [InlineData(Priority.Normal, 24)]
    [InlineData(Priority.Low, 72)]
    public void CalculateSlaDeadline_ValidPriority_AddsHours(Priority priority, int hours)
    {
        // Arrange
        var expected = Start.AddHours(hours);

        // Act
        var deadline = SlaCalculator.CalculateSlaDeadline(Start, priority);

        // Assert
        Assert.Equal(expected, deadline);
    }

    private static readonly TicketInput Input = new TicketInput(1, 1, "Ремонт", "", Priority.Critical, null);
    private static readonly TicketInfo Ticket = new TicketInfo(42, Input, Status.New, Start, "Анна", "ПК", "", new List<Transition>(), new List<string>());

    [Fact]
    public void IsOverdue_BeforeDeadline_ReturnsFalse()
    {
        // Arrange
        var now = Start.AddMinutes(239); // 3 ч 59 мин

        // Act
        bool overdue = TicketService.IsOverdue(Ticket, now);

        // Assert
        Assert.False(overdue);
    }

    [Fact]
    public void IsOverdue_AtDeadline_ReturnsFalse()
    {
        // Arrange
        var now = Start.AddMinutes(240); // 4 ч 00 мин

        // Act
        bool overdue = TicketService.IsOverdue(Ticket, now);

        // Assert
        Assert.False(overdue);
    }

    [Fact]
    public void IsOverdue_AfterDeadline_ReturnsTrue()
    {
        // Arrange
        var now = Start.AddMinutes(241); // 4 ч 01 мин

        // Act
        bool overdue = TicketService.IsOverdue(Ticket, now);

        // Assert
        Assert.True(overdue);
    }
}

public class StatusTransitionValidatorTests
{
    // Столбцы идут в порядке New, InProgress, Resolved, Closed, Cancelled.
    [Theory]
    [InlineData(Status.New,        false, true,  false, false, true)]
    [InlineData(Status.InProgress, false, false, true,  false, true)]
    [InlineData(Status.Resolved,   false, false, false, true,  false)]
    [InlineData(Status.Closed,     false, false, false, false, false)]
    [InlineData(Status.Cancelled,  false, false, false, false, false)]
    public void IsTransitionAllowed_AnyStatus_MatchesMatrix(Status from,
        bool toNew, bool toProgress, bool toResolved, bool toClosed, bool toCancelled)
    {
        // Arrange
        Status[] targets = { Status.New, Status.InProgress, Status.Resolved, Status.Closed, Status.Cancelled };
        bool[] expected = { toNew, toProgress, toResolved, toClosed, toCancelled };

        // Act
        bool[] actual = new bool[targets.Length];
        for (int i = 0; i < targets.Length; i++)
        {
            actual[i] = StatusTransitionValidator.IsTransitionAllowed(from, targets[i]);
        }

        // Assert
        Assert.Equal(expected, actual);
    }
}

public class TicketServiceTests
{
    private static TicketInput CreateInput()
    {
        return new TicketInput(1, 1, "Ремонт", "", Priority.Normal, null);
    }

    private static TicketService CreateService()
    {
        var ticket = new TicketInfo(42, CreateInput(), Status.Closed, DateTimeOffset.UnixEpoch,
            "Анна", "ПК", "", new List<Transition>(), new List<string>());
        var fake = new FakeStore(ticket);
        return new TicketService(fake, fake, fake);
    }

    [Fact]
    public async Task ChangeStatusAsync_ClosedToNew_ThrowsDomainException()
    {
        // Arrange
        var service = CreateService();

        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            service.ChangeStatusAsync(42, Status.New, 1));

        // Assert
        Assert.Contains("Недопустимый переход", error.Message);
    }

    [Fact]
    public async Task CreateTicketAsync_EmptyTitle_ThrowsDomainException()
    {
        // Arrange
        var service = CreateService();
        var input = CreateInput();
        input.Title = "";

        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() => service.CreateTicketAsync(input));

        // Assert
        Assert.Contains("Заголовок", error.Message);
    }

    [Fact]
    public async Task CreateTicketAsync_LongDescription_ThrowsDomainException()
    {
        // Arrange
        var service = CreateService();
        var input = CreateInput();
        input.Description = new string('а', 2001);

        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() => service.CreateTicketAsync(input));

        // Assert
        Assert.Contains("2000", error.Message);
    }

    [Fact]
    public async Task CreateTicketAsync_UnknownPriority_ThrowsDomainException()
    {
        // Arrange
        var service = CreateService();
        var input = CreateInput();
        input.Priority = (Priority)99;

        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() => service.CreateTicketAsync(input));

        // Assert
        Assert.Contains("Неизвестный приоритет", error.Message);
    }

    [Fact]
    public async Task CreateTicketAsync_MaxDescription_ReturnsNewId()
    {
        // Arrange
        var service = CreateService();
        var input = CreateInput();
        input.Description = new string('а', 2000);

        // Act
        int id = await service.CreateTicketAsync(input);

        // Assert
        Assert.Equal(43, id);
    }
}
