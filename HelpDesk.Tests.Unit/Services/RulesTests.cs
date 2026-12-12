using HelpDesk.Core;

namespace HelpDesk.Tests.Unit;

public class RulesTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 12, 23, 59, 59, TimeSpan.FromHours(5));
    private static readonly TicketInput Input = new(1, 1, "Ремонт", "", Priority.Critical, null);
    private static readonly TicketInfo Ticket = new(42, Input, Status.InProgress, Start, "Анна", "ПК", "", [], []);

    [Theory]
    [InlineData(Priority.Critical, 4)]
    [InlineData(Priority.High, 8)]
    [InlineData(Priority.Normal, 24)]
    [InlineData(Priority.Low, 72)]
    public void CalculateSlaDeadline_ValidPriority_AddsHours(Priority priority, int hours)
    {
        // Arrange
        var expected = Start.ToUniversalTime().AddHours(hours);
        // Act
        var actual = SlaCalculator.CalculateSlaDeadline(Start, priority);
        // Assert
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(239, false)]
    [InlineData(240, false)]
    [InlineData(241, true)]
    public void IsOverdue_Critical_ChecksBoundary(int minutes, bool expected)
    {
        // Arrange
        var now = Start.AddMinutes(minutes);
        // Act
        var actual = TicketService.IsOverdue(Ticket, now);
        // Assert
        Assert.Equal(expected, actual);
    }

    public static IEnumerable<object[]> Matrix()
    {
        var allowed = new Dictionary<Status, Status[]>
        {
            [Status.New] = [Status.InProgress, Status.Cancelled],
            [Status.InProgress] = [Status.Resolved, Status.Cancelled],
            [Status.Resolved] = [Status.Closed],
            [Status.Closed] = [],
            [Status.Cancelled] = []
        };
        foreach (var from in Enum.GetValues<Status>())
            foreach (var to in Enum.GetValues<Status>())
                yield return new object[] { from, to, allowed[from].Contains(to) };
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void IsTransitionAllowed_AllPairs_MatchesMatrix(Status from, Status to, bool expected)
    {
        // Arrange: independent matrix supplied by MemberData.
        // Act
        var actual = StatusTransitionValidator.IsTransitionAllowed(from, to);
        // Assert
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ChangeStatusAsync_ClosedToNew_ThrowsDomainException()
    {
        // Arrange
        var fake = new FakeStore(Ticket with { Status = Status.Closed });
        var service = new TicketService(fake, fake, fake);
        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            service.ChangeStatusAsync(42, Status.New, 1));
        // Assert
        Assert.Contains("Недопустимый переход", error.Message);
    }

    [Theory]
    [InlineData("", 0, 3, "Заголовок")]
    [InlineData("  ", 0, 3, "Заголовок")]
    [InlineData("ПК", 2001, 3, "Описание")]
    [InlineData("ПК", 1, 99, "приоритет")]
    public async Task CreateTicketAsync_InvalidInput_ThrowsDomainException(
        string title, int length, int priority, string message)
    {
        // Arrange
        var fake = new FakeStore(Ticket);
        var service = new TicketService(fake, fake, fake);
        var input = Input with { Title = title, Description = new string('a', length), Priority = (Priority)priority };
        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() => service.CreateTicketAsync(input));
        // Assert
        Assert.Contains(message, error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2000)]
    public async Task CreateTicketAsync_ValidDescription_ReturnsId(int length)
    {
        // Arrange
        var fake = new FakeStore(Ticket);
        var service = new TicketService(fake, fake, fake);
        var input = Input with { Description = new string('а', length) };
        // Act
        int id = await service.CreateTicketAsync(input);
        // Assert
        Assert.Equal(43, id);
    }

    [Fact]
    public async Task GetStatisticsAsync_EmptyList_ReturnsNoAverage()
    {
        // Arrange
        var fake = new FakeStore();
        var service = new TicketService(fake, fake, fake);
        // Act
        var report = await service.GetStatisticsAsync();
        // Assert
        Assert.Null(report.AverageHours);
    }

    [Fact]
    public async Task GetStatisticsAsync_ClosedTicket_UsesResolutionTime()
    {
        // Arrange
        var fake = new FakeStore(Ticket with { Status = Status.Closed, StatusHistory =
            [new(Status.InProgress, Status.Resolved, Start.AddHours(2), "Иван"),
             new(Status.Resolved, Status.Closed, Start.AddHours(5), "Анна")] });
        var service = new TicketService(fake, fake, fake);
        // Act
        var report = await service.GetStatisticsAsync();
        // Assert
        Assert.Equal(2d, report.AverageHours);
    }
}
