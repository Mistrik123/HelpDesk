using HelpDesk.Core;

namespace HelpDesk.Tests.Unit;


public class StatusTransitionValidatorTests
{
    // Столбцы идут в порядке New, InProgress, Resolved, Closed, Cancelled.
    [Theory]
    [InlineData(Status.New, false, true, false, false, true)]
    [InlineData(Status.InProgress, false, false, true, false, true)]
    [InlineData(Status.Resolved, false, false, false, true, false)]
    [InlineData(Status.Closed, false, false, false, false, false)]
    [InlineData(Status.Cancelled, false, false, false, false, false)]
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