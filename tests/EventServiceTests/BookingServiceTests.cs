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

    private async Task<BookingDto> WaitForStatus(Guid bookingId, BookingStatus expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        BookingDto? booking = null;

        while (DateTime.UtcNow < deadline)
        {
            booking = await _bookingService.GetBookingByIdAsync(bookingId);
            if (booking.Status == expected)
                break;

            await Task.Delay(100);
        }

        Assert.NotNull(booking);
        return booking;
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
    public async Task CreateBooking_DecreasesAvailableSeats()
    {
        var eventId = CreateTestEvent(totalSeats: 3);

        await _bookingService.CreateBookingAsync(eventId);

        var stored = _store.GetEventById(eventId)!;
        Assert.Equal(3, stored.TotalSeats);
        Assert.Equal(2, stored.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_MultipleUpToLimit_AllSucceedWithUniqueIds()
    {
        var eventId = CreateTestEvent(totalSeats: 3);

        var bookings = new List<BookingDto>();
        for (var i = 0; i < 3; i++)
        {
            bookings.Add(await _bookingService.CreateBookingAsync(eventId));
            Assert.Equal(2 - i, _store.GetEventById(eventId)!.AvailableSeats);
        }

        Assert.Equal(3, bookings.Select(b => b.Id).Distinct().Count());
        Assert.Equal(0, _store.GetEventById(eventId)!.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_WhenNoSeatsLeft_ThrowsNoAvailableSeats()
    {
        var eventId = CreateTestEvent(totalSeats: 1);
        await _bookingService.CreateBookingAsync(eventId);

        await Assert.ThrowsAsync<NoAvailableSeatsException>(
            () => _bookingService.CreateBookingAsync(eventId));

        Assert.Equal(0, _store.GetEventById(eventId)!.AvailableSeats);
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
    public async Task RejectBooking_AndReleaseSeats_RestoresAvailableSeats()
    {
        var eventId = CreateTestEvent(totalSeats: 1);
        var created = await _bookingService.CreateBookingAsync(eventId);

        var booking = _store.GetBookingById(created.Id)!;
        booking.Reject();
        _store.UpdateBooking(booking);

        _store.UpdateEvent(eventId, ev => ev.ReleaseSeats());

        Assert.Equal(BookingStatus.Rejected, _store.GetBookingById(created.Id)!.Status);
        Assert.Equal(1, _store.GetEventById(eventId)!.AvailableSeats);
    }

    [Fact]
    public async Task RejectBooking_AndReleaseSeats_AllowsNewBooking()
    {
        var eventId = CreateTestEvent(totalSeats: 1);
        var first = await _bookingService.CreateBookingAsync(eventId);

        var booking = _store.GetBookingById(first.Id)!;
        booking.Reject();
        _store.UpdateBooking(booking);

        _store.UpdateEvent(eventId, ev => ev.ReleaseSeats());

        var second = await _bookingService.CreateBookingAsync(eventId);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(BookingStatus.Pending, second.Status);
        Assert.Equal(0, _store.GetEventById(eventId)!.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_ConcurrentRequests_DoesNotOverbook()
    {
        var eventId = CreateTestEvent(totalSeats: 5);
        var tasks = Enumerable.Range(0, 20)
            .Select(_ => Task.Run(async () =>
            {
                try
                {
                    await _bookingService.CreateBookingAsync(eventId);
                    return true;
                }
                catch (NoAvailableSeatsException)
                {
                    return false;
                }
            }))
            .ToList();

        var results = await Task.WhenAll(tasks);
        var bookings = _store.GetPendingBookings();

        Assert.Equal(5, results.Count(success => success));
        Assert.Equal(15, results.Count(success => !success));
        Assert.Equal(0, _store.GetEventById(eventId)!.AvailableSeats);
        Assert.Equal(5, bookings.Count);
        Assert.Equal(5, bookings.Select(b => b.Id).Distinct().Count());
    }

    [Fact]
    public async Task CreateBooking_ConcurrentRequests_AssignsUniqueIds()
    {
        var eventId = CreateTestEvent(totalSeats: 10);
        var tasks = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => _bookingService.CreateBookingAsync(eventId)))
            .ToList();

        var bookings = await Task.WhenAll(tasks);

        Assert.Equal(10, bookings.Select(b => b.Id).Distinct().Count());
        Assert.Equal(0, _store.GetEventById(eventId)!.AvailableSeats);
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
    public async Task UpdateEvent_PreservesReservedSeats()
    {
        var eventId = CreateTestEvent(totalSeats: 5);
        await _bookingService.CreateBookingAsync(eventId);

        var updated = new Event(new EventDto
        {
            Title = "Updated",
            StartAt = new DateTime(2025, 6, 1, 10, 0, 0),
            EndAt = new DateTime(2025, 6, 1, 12, 0, 0),
            TotalSeats = 5
        });

        var result = _eventService.UpdateEvent(eventId, updated);

        Assert.Equal(5, result.TotalSeats);
        Assert.Equal(4, result.AvailableSeats);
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
        var service = new BackgroundBookingService(
            _store, _store, NullLogger<BackgroundBookingService>.Instance, TimeSpan.FromMilliseconds(10));

        await service.StartAsync(CancellationToken.None);
        try
        {
            var processed = await WaitForStatus(created.Id, BookingStatus.Confirmed);

            Assert.Equal(BookingStatus.Confirmed, processed.Status);
            Assert.NotNull(processed.ProcessedAt);
            Assert.Equal(9, _store.GetEventById(eventId)!.AvailableSeats);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task BackgroundService_RejectsBooking_WhenEventWasDeleted()
    {
        var eventId = CreateTestEvent();
        var created = await _bookingService.CreateBookingAsync(eventId);
        _eventService.RemoveEvent(eventId);
        var service = new BackgroundBookingService(
            _store, _store, NullLogger<BackgroundBookingService>.Instance, TimeSpan.FromMilliseconds(10));

        await service.StartAsync(CancellationToken.None);
        try
        {
            var processed = await WaitForStatus(created.Id, BookingStatus.Rejected);

            Assert.Equal(BookingStatus.Rejected, processed.Status);
            Assert.NotNull(processed.ProcessedAt);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
