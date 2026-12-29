using EventsApi.Models;

namespace EventServiceTests;

public class BookingTests
{
    [Fact]
    public void CreatePending_SetsInitialState()
    {
        var eventId = Guid.NewGuid();
        var before = DateTime.UtcNow;

        var booking = Booking.CreatePending(eventId);

        Assert.NotEqual(Guid.Empty, booking.Id);
        Assert.Equal(eventId, booking.EventId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Null(booking.ProcessedAt);
        Assert.True(booking.CreatedAt >= before);
        Assert.True(booking.CreatedAt <= DateTime.UtcNow);
    }

    [Fact]
    public void Confirm_TransitionsPendingToConfirmed()
    {
        var booking = Booking.CreatePending(Guid.NewGuid());

        booking.Confirm();

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.NotNull(booking.ProcessedAt);
    }

    [Fact]
    public void Reject_TransitionsPendingToRejected()
    {
        var booking = Booking.CreatePending(Guid.NewGuid());

        booking.Reject();

        Assert.Equal(BookingStatus.Rejected, booking.Status);
        Assert.NotNull(booking.ProcessedAt);
    }

    [Fact]
    public void Confirm_WhenAlreadyConfirmed_Throws()
    {
        var booking = Booking.CreatePending(Guid.NewGuid());
        booking.Confirm();

        Assert.Throws<InvalidOperationException>(() => booking.Confirm());
    }

    [Fact]
    public void Reject_WhenAlreadyConfirmed_Throws()
    {
        var booking = Booking.CreatePending(Guid.NewGuid());
        booking.Confirm();

        Assert.Throws<InvalidOperationException>(() => booking.Reject());
    }

    [Fact]
    public void Clone_CreatesIndependentCopy()
    {
        var booking = Booking.CreatePending(Guid.NewGuid());

        var clone = booking.Clone();
        clone.Confirm();

        Assert.NotSame(booking, clone);
        Assert.Equal(booking.Id, clone.Id);
        Assert.Equal(booking.EventId, clone.EventId);
        Assert.Equal(booking.CreatedAt, clone.CreatedAt);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Null(booking.ProcessedAt);
        Assert.Equal(BookingStatus.Confirmed, clone.Status);
        Assert.NotNull(clone.ProcessedAt);
    }
}
