using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;
using EventsApi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventServiceTests;

public class BookingServiceTests : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _context;
    private readonly IEventService _eventService;
    private readonly IBookingService _bookingService;

    public BookingServiceTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(dbName));
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IBookingService, BookingService>();
        _serviceProvider = services.BuildServiceProvider();
        _scope = _serviceProvider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _eventService = _scope.ServiceProvider.GetRequiredService<IEventService>();
        _bookingService = _scope.ServiceProvider.GetRequiredService<IBookingService>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _serviceProvider.Dispose();
    }

    private async Task<Guid> CreateTestEvent(int totalSeats = 10, string title = "Test")
    {
        var ev = await _eventService.AddEventAsync(new Event(new EventDto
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

    private BackgroundBookingService CreateBackgroundService()
    {
        return new BackgroundBookingService(
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackgroundBookingService>.Instance,
            TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public async Task CreateBooking_ForExistingEvent_ReturnsPending()
    {
        var eventId = await CreateTestEvent();

        var booking = await _bookingService.CreateBookingAsync(eventId);

        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(eventId, booking.EventId);
        Assert.Null(booking.ProcessedAt);
        Assert.NotEqual(Guid.Empty, booking.Id);
    }

    [Fact]
    public async Task CreateBooking_DecreasesAvailableSeats()
    {
        var eventId = await CreateTestEvent(totalSeats: 3);

        await _bookingService.CreateBookingAsync(eventId);

        var stored = await _context.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        Assert.Equal(3, stored.TotalSeats);
        Assert.Equal(2, stored.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_MultipleUpToLimit_AllSucceedWithUniqueIds()
    {
        var eventId = await CreateTestEvent(totalSeats: 3);

        var bookings = new List<BookingDto>();
        for (var i = 0; i < 3; i++)
        {
            bookings.Add(await _bookingService.CreateBookingAsync(eventId));
            var stored = await _context.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
            Assert.Equal(2 - i, stored.AvailableSeats);
        }

        Assert.Equal(3, bookings.Select(b => b.Id).Distinct().Count());
        var finalEvent = await _context.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        Assert.Equal(0, finalEvent.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_WhenNoSeatsLeft_ThrowsNoAvailableSeats()
    {
        var eventId = await CreateTestEvent(totalSeats: 1);
        await _bookingService.CreateBookingAsync(eventId);

        await Assert.ThrowsAsync<NoAvailableSeatsException>(
            () => _bookingService.CreateBookingAsync(eventId));

        var stored = await _context.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        Assert.Equal(0, stored.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_MultipleForSameEvent_UniqueIds()
    {
        var eventId = await CreateTestEvent();

        var first = await _bookingService.CreateBookingAsync(eventId);
        var second = await _bookingService.CreateBookingAsync(eventId);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(eventId, first.EventId);
        Assert.Equal(eventId, second.EventId);
    }

    [Fact]
    public async Task GetBooking_ReturnsCorrectInfo()
    {
        var eventId = await CreateTestEvent();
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
        var eventId = await CreateTestEvent();
        var created = await _bookingService.CreateBookingAsync(eventId);

        var stored = await _context.Bookings.FirstAsync(b => b.Id == created.Id);
        stored.Confirm();
        await _context.SaveChangesAsync();

        var fetched = await _bookingService.GetBookingByIdAsync(created.Id);

        Assert.Equal(BookingStatus.Confirmed, fetched.Status);
        Assert.NotNull(fetched.ProcessedAt);
    }

    [Fact]
    public async Task RejectBooking_AndReleaseSeats_RestoresAvailableSeats()
    {
        var eventId = await CreateTestEvent(totalSeats: 1);
        var created = await _bookingService.CreateBookingAsync(eventId);

        var booking = await _context.Bookings.FirstAsync(b => b.Id == created.Id);
        booking.Reject();

        var ev = await _context.Events.FirstAsync(e => e.Id == eventId);
        ev.ReleaseSeats();
        await _context.SaveChangesAsync();

        var storedBooking = await _context.Bookings.AsNoTracking().FirstAsync(b => b.Id == created.Id);
        var storedEvent = await _context.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        Assert.Equal(BookingStatus.Rejected, storedBooking.Status);
        Assert.Equal(1, storedEvent.AvailableSeats);
    }

    [Fact]
    public async Task RejectBooking_AndReleaseSeats_AllowsNewBooking()
    {
        var eventId = await CreateTestEvent(totalSeats: 1);
        var first = await _bookingService.CreateBookingAsync(eventId);

        var booking = await _context.Bookings.FirstAsync(b => b.Id == first.Id);
        booking.Reject();

        var ev = await _context.Events.FirstAsync(e => e.Id == eventId);
        ev.ReleaseSeats();
        await _context.SaveChangesAsync();

        var second = await _bookingService.CreateBookingAsync(eventId);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(BookingStatus.Pending, second.Status);
        var storedEvent = await _context.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        Assert.Equal(0, storedEvent.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_ConcurrentRequests_DoesNotOverbook()
    {
        var eventId = await CreateTestEvent(totalSeats: 5);
        var tasks = Enumerable.Range(0, 20)
            .Select(_ => Task.Run(async () =>
            {
                using var scope = _serviceProvider.CreateScope();
                var bookingService = scope.ServiceProvider.GetRequiredService<IBookingService>();
                try
                {
                    await bookingService.CreateBookingAsync(eventId);
                    return true;
                }
                catch (NoAvailableSeatsException)
                {
                    return false;
                }
            }))
            .ToList();

        var results = await Task.WhenAll(tasks);

        using var verifyScope = _serviceProvider.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storedEvent = await verifyContext.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        var bookings = await verifyContext.Bookings.AsNoTracking().ToListAsync();

        Assert.Equal(5, results.Count(success => success));
        Assert.Equal(15, results.Count(success => !success));
        Assert.Equal(0, storedEvent.AvailableSeats);
        Assert.Equal(5, bookings.Count);
        Assert.Equal(5, bookings.Select(b => b.Id).Distinct().Count());
    }

    [Fact]
    public async Task CreateBooking_ConcurrentRequests_AssignsUniqueIds()
    {
        var eventId = await CreateTestEvent(totalSeats: 10);
        var tasks = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(async () =>
            {
                using var scope = _serviceProvider.CreateScope();
                var bookingService = scope.ServiceProvider.GetRequiredService<IBookingService>();
                return await bookingService.CreateBookingAsync(eventId);
            }))
            .ToList();

        var bookings = await Task.WhenAll(tasks);

        Assert.Equal(10, bookings.Select(b => b.Id).Distinct().Count());
        using var verifyScope = _serviceProvider.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storedEvent = await verifyContext.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
        Assert.Equal(0, storedEvent.AvailableSeats);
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
        var eventId = await CreateTestEvent();
        await _eventService.RemoveEventAsync(eventId);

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
        var eventId = await CreateTestEvent(totalSeats: 5);
        await _bookingService.CreateBookingAsync(eventId);

        var updated = new Event(new EventDto
        {
            Title = "Updated",
            StartAt = new DateTime(2025, 6, 1, 10, 0, 0),
            EndAt = new DateTime(2025, 6, 1, 12, 0, 0),
            TotalSeats = 5
        });

        var result = await _eventService.UpdateEventAsync(eventId, updated);

        Assert.Equal(5, result.TotalSeats);
        Assert.Equal(4, result.AvailableSeats);
    }

    [Fact]
    public async Task CreateBooking_StoresPendingBookingInDatabase()
    {
        var eventId = await CreateTestEvent();

        var created = await _bookingService.CreateBookingAsync(eventId);

        var stored = await _context.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == created.Id);
        Assert.NotNull(stored);
        Assert.Equal(eventId, stored.EventId);
        Assert.Equal(BookingStatus.Pending, stored.Status);
        Assert.Null(stored.ProcessedAt);
    }

    [Fact]
    public async Task GetPendingBookings_ReturnsOnlyPending()
    {
        var eventId = await CreateTestEvent();
        var pending = await _bookingService.CreateBookingAsync(eventId);
        var confirmed = await _bookingService.CreateBookingAsync(eventId);

        var stored = await _context.Bookings.FirstAsync(b => b.Id == confirmed.Id);
        stored.Confirm();
        await _context.SaveChangesAsync();

        var pendingBookings = await _context.Bookings
            .AsNoTracking()
            .Where(b => b.Status == BookingStatus.Pending)
            .ToListAsync();

        var only = Assert.Single(pendingBookings);
        Assert.Equal(pending.Id, only.Id);
    }

    [Fact]
    public async Task BackgroundService_ConfirmsPendingBooking_AndSetsProcessedAt()
    {
        var eventId = await CreateTestEvent();
        var created = await _bookingService.CreateBookingAsync(eventId);
        var service = CreateBackgroundService();

        await service.StartAsync(CancellationToken.None);
        try
        {
            var processed = await WaitForStatus(created.Id, BookingStatus.Confirmed);

            Assert.Equal(BookingStatus.Confirmed, processed.Status);
            Assert.NotNull(processed.ProcessedAt);

            using var verifyScope = _serviceProvider.CreateScope();
            var verifyContext = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storedEvent = await verifyContext.Events.AsNoTracking().FirstAsync(e => e.Id == eventId);
            Assert.Equal(9, storedEvent.AvailableSeats);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task BackgroundService_RejectsBooking_WhenEventIsMissing()
    {
        var booking = Booking.CreatePending(Guid.NewGuid());
        _context.Bookings.Add(booking);
        await _context.SaveChangesAsync();
        var service = CreateBackgroundService();

        await service.StartAsync(CancellationToken.None);
        try
        {
            var processed = await WaitForStatus(booking.Id, BookingStatus.Rejected);

            Assert.Equal(BookingStatus.Rejected, processed.Status);
            Assert.NotNull(processed.ProcessedAt);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
