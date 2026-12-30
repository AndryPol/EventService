using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;
using EventsApi.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventServiceTests;

public class BookingServiceTests
{
    private readonly InMemoryDataStore _store;
    private readonly EventService _eventService;
    private readonly BookingService _bookingService;

    public BookingServiceTests()
    {
        _store = new InMemoryDataStore();
        _eventService = new EventService(_store);
        _bookingService = new BookingService(_store, _store);
    }

    private Guid CreateTestEvent(int totalSeats = 10, string title = "Test")
    {
        var ev = _eventService.AddEvent(new Event(new EventDto
        {
            Title = title,
            StartAt = new DateTime(2025, 6, 1, 10, 0, 0),
            EndAt = new DateTime(2025, 6, 1, 12, 0, 0),
            TotalSeats = totalSeats
        }));
        return ev.Id;
    }

    [Fact]
    public async Task CreateBooking_ForExistingEvent_ReturnsPending()
    {
        var eventId = CreateTestEvent();

        var booking = await _bookingService.CreateBookingAsync(eventId);

        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(eventId, booking.EventId);
        Assert.Null(booking.ProcessedAt);
        Assert.NotEqual(Guid.Empty, booking.Id);
    }

    [Fact]
    public async Task CreateBooking_MultipleForSameEvent_UniqueIds()
    {
        var eventId = CreateTestEvent();

        var first = await _bookingService.CreateBookingAsync(eventId);
        var second = await _bookingService.CreateBookingAsync(eventId);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(eventId, first.EventId);
        Assert.Equal(eventId, second.EventId);
    }

    [Fact]
    public async Task GetBooking_ReturnsCorrectInfo()
    {
        var eventId = CreateTestEvent();
        var created = await _bookingService.CreateBookingAsync(eventId);

        var fetched = await _bookingService.GetBookingByIdAsync(created.Id);

        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(created.EventId, fetched.EventId);
        Assert.Equal(BookingStatus.Pending, fetched.Status);
        Assert.Equal(created.CreatedAt, fetched.CreatedAt);
    }

    [Fact]
    public async Task GetBooking_ReflectsStatusChange()
    {
        var eventId = CreateTestEvent();
        var created = await _bookingService.CreateBookingAsync(eventId);

        var stored = _store.GetBookingById(created.Id)!;
        stored.Confirm();
        _store.UpdateBooking(stored);

        var fetched = await _bookingService.GetBookingByIdAsync(created.Id);

        Assert.Equal(BookingStatus.Confirmed, fetched.Status);
        Assert.NotNull(fetched.ProcessedAt);
    }

    [Fact]
    public async Task CreateBooking_ForMissingEvent_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _bookingService.CreateBookingAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateBooking_ForDeletedEvent_ThrowsNotFound()
    {
        var eventId = CreateTestEvent();
        _eventService.RemoveEvent(eventId);

        await Assert.ThrowsAsync<NotFoundException>(
            () => _bookingService.CreateBookingAsync(eventId));
    }

    [Fact]
    public async Task GetBooking_ForMissingId_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _bookingService.GetBookingByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateBooking_StoresPendingBookingInStore()
    {
        var eventId = CreateTestEvent();

        var created = await _bookingService.CreateBookingAsync(eventId);

        var stored = _store.GetBookingById(created.Id);
        Assert.NotNull(stored);
        Assert.Equal(eventId, stored.EventId);
        Assert.Equal(BookingStatus.Pending, stored.Status);
        Assert.Null(stored.ProcessedAt);
    }

    [Fact]
    public async Task GetPendingBookings_ReturnsOnlyPending()
    {
        var eventId = CreateTestEvent();
        var pending = await _bookingService.CreateBookingAsync(eventId);
        var confirmed = await _bookingService.CreateBookingAsync(eventId);

        var stored = _store.GetBookingById(confirmed.Id)!;
        stored.Confirm();
        _store.UpdateBooking(stored);

        var result = _store.GetPendingBookings();

        var only = Assert.Single(result);
        Assert.Equal(pending.Id, only.Id);
    }

    [Fact]
    public async Task BackgroundService_ConfirmsPendingBooking_AndSetsProcessedAt()
    {
        var eventId = CreateTestEvent();
        var created = await _bookingService.CreateBookingAsync(eventId);
        var service = new BackgroundBookingService(_store, NullLogger<BackgroundBookingService>.Instance);

        await service.StartAsync(CancellationToken.None);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            BookingDto? processed = null;

            while (DateTime.UtcNow < deadline)
            {
                processed = await _bookingService.GetBookingByIdAsync(created.Id);
                if (processed.Status == BookingStatus.Confirmed)
                    break;

                await Task.Delay(100);
            }

            Assert.NotNull(processed);
            Assert.Equal(BookingStatus.Confirmed, processed.Status);
            Assert.NotNull(processed.ProcessedAt);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
