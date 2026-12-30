using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;

namespace EventServiceTests;

public class EventTests
{
    private static EventDto ValidDto() => new()
    {
        Title = "Test",
        Description = "desc",
        StartAt = new DateTime(2025, 6, 1, 10, 0, 0),
        EndAt = new DateTime(2025, 6, 1, 12, 0, 0),
        TotalSeats = 10
    };

    [Fact]
    public void Constructor_Throws_WhenEndAtBeforeStartAt()
    {
        var dto = ValidDto();
        dto.StartAt = new DateTime(2025, 6, 1, 12, 0, 0);
        dto.EndAt = new DateTime(2025, 6, 1, 10, 0, 0);

        Assert.Throws<AppValidationException>(() => new Event(dto));
    }

    [Fact]
    public void Constructor_Throws_WhenEndAtEqualsStartAt()
    {
        var dto = ValidDto();
        dto.StartAt = new DateTime(2025, 6, 1, 10, 0, 0);
        dto.EndAt = new DateTime(2025, 6, 1, 10, 0, 0);

        Assert.Throws<AppValidationException>(() => new Event(dto));
    }

    [Fact]
    public void Constructor_CopiesFieldsFromDto()
    {
        var dto = ValidDto();
        var ev = new Event(dto);

        Assert.Equal(dto.Title, ev.Title);
        Assert.Equal(dto.Description, ev.Description);
        Assert.Equal(dto.StartAt, ev.StartAt);
        Assert.Equal(dto.EndAt, ev.EndAt);
    }

    [Fact]
    public void Clone_CreatesIndependentCopy()
    {
        var ev = new Event(ValidDto());
        ev.Id = Guid.NewGuid();

        var clone = ev.Clone();

        Assert.NotSame(ev, clone);
        Assert.Equal(ev.Id, clone.Id);
        Assert.Equal(ev.Title, clone.Title);
        Assert.Equal(ev.StartAt, clone.StartAt);
    }

    [Fact]
    public void Clone_ModificationDoesNotAffectOriginal()
    {
        var ev = new Event(ValidDto());
        ev.Id = Guid.NewGuid();

        var clone = ev.Clone();
        clone.Title = "Changed";

        Assert.Equal("Test", ev.Title);
        Assert.Equal("Changed", clone.Title);
    }

    [Fact]
    public void Constructor_Throws_WhenTotalSeatsNotPositive()
    {
        var dto = ValidDto();
        dto.TotalSeats = 0;

        Assert.Throws<AppValidationException>(() => new Event(dto));
    }

    [Fact]
    public void Constructor_SetsAvailableSeatsEqualToTotalSeats()
    {
        var dto = ValidDto();
        dto.TotalSeats = 7;

        var ev = new Event(dto);

        Assert.Equal(7, ev.TotalSeats);
        Assert.Equal(7, ev.AvailableSeats);
    }

    [Fact]
    public void TryReserveSeats_DecreasesAvailableSeats()
    {
        var ev = new Event(ValidDto());

        var result = ev.TryReserveSeats();

        Assert.True(result);
        Assert.Equal(9, ev.AvailableSeats);
    }

    [Fact]
    public void TryReserveSeats_ReturnsFalse_WhenNotEnoughSeats()
    {
        var ev = new Event(ValidDto());
        ev.TryReserveSeats(10);

        var result = ev.TryReserveSeats();

        Assert.False(result);
        Assert.Equal(0, ev.AvailableSeats);
    }

    [Fact]
    public void ReleaseSeats_IncreasesAvailableSeats()
    {
        var ev = new Event(ValidDto());
        ev.TryReserveSeats();

        ev.ReleaseSeats();

        Assert.Equal(10, ev.AvailableSeats);
    }

    [Fact]
    public void Clone_CopiesSeats()
    {
        var ev = new Event(ValidDto());
        ev.TryReserveSeats(3);

        var clone = ev.Clone();

        Assert.Equal(ev.TotalSeats, clone.TotalSeats);
        Assert.Equal(ev.AvailableSeats, clone.AvailableSeats);
    }
}