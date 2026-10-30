using SmartParking.Parking.Application.Features.ParkingLots.Queries.IsLotManagedBy;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Queries;

/// <summary>
/// Unit tests for <see cref="IsLotManagedByHandler"/> using AAA framework.
/// </summary>
public class IsLotManagedByHandlerTests
{
    private readonly Mock<IParkingLotRepository> _lotRepositoryMock;
    private readonly IsLotManagedByHandler _handler;

    public IsLotManagedByHandlerTests()
    {
        _lotRepositoryMock = new Mock<IParkingLotRepository>();
        _handler = new IsLotManagedByHandler(_lotRepositoryMock.Object);
    }

    [Fact]
    public async Task Handle_WhenLotIsManagedByManager_ShouldReturnTrue()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var query = new IsLotManagedByQuery(lotId, managerId);

        _lotRepositoryMock
            .Setup(r => r.IsManagedByAsync(lotId, managerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        _lotRepositoryMock.Verify(r => r.IsManagedByAsync(lotId, managerId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenLotIsNotManagedByManager_ShouldReturnFalse()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var query = new IsLotManagedByQuery(lotId, managerId);

        _lotRepositoryMock
            .Setup(r => r.IsManagedByAsync(lotId, managerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().BeFalse();
        _lotRepositoryMock.Verify(r => r.IsManagedByAsync(lotId, managerId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
