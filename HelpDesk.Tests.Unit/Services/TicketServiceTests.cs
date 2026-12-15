using HelpDesk.Core;

namespace HelpDesk.Tests.Unit;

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
