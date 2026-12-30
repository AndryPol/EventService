using EventsApi.DataAccess;
using EventsApi.Models;

namespace EventsApi.Services;

public class BackgroundBookingService : BackgroundService
{
    private static readonly TimeSpan DefaultProcessingDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly IBookingStore _bookings;
    private readonly IEventStore _events;
    private readonly ILogger<BackgroundBookingService> _logger;
    private readonly TimeSpan _processingDelay;
    private readonly SemaphoreSlim _processingSemaphore = new(1, 1);

    public BackgroundBookingService(
        IBookingStore bookings,
        IEventStore events,
        ILogger<BackgroundBookingService> logger)
        : this(bookings, events, logger, DefaultProcessingDelay)
    {
    }

    public BackgroundBookingService(
        IBookingStore bookings,
        IEventStore events,
        ILogger<BackgroundBookingService> logger,
        TimeSpan processingDelay)
    {
        _bookings = bookings;
        _events = events;
        _logger = logger;
        _processingDelay = processingDelay;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("BookingHostedService started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pending = _bookings.GetPendingBookings();

                if (pending.Count > 0)
                {
                    _logger.LogInformation(
                        "Processing {Count} pending bookings in parallel.", pending.Count);

                    var tasks = pending.Select(booking => ProcessBookingAsync(booking, stoppingToken));
                    await Task.WhenAll(tasks);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in BookingHostedService loop.");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("BookingHostedService stopped.");
    }

    private async Task ProcessBookingAsync(Booking booking, CancellationToken stoppingToken)
    {
        _logger.LogInformation("Processing booking {BookingId}...", booking.Id);

        await Task.Delay(_processingDelay, stoppingToken);
        await _processingSemaphore.WaitAsync(stoppingToken);

        try
        {
            var ev = _events.GetEventById(booking.EventId);

            if (ev is null)
            {
                booking.Reject();
                _bookings.UpdateBooking(booking);

                _logger.LogWarning(
                    "Booking {BookingId} rejected: event {EventId} was not found.",
                    booking.Id, booking.EventId);
                return;
            }

            booking.Confirm();
            _bookings.UpdateBooking(booking);

            _logger.LogInformation(
                "Booking {BookingId} processed: {Status} at {ProcessedAt}",
                booking.Id, booking.Status, booking.ProcessedAt);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while processing booking {BookingId}.", booking.Id);

            var rejected = false;
            if (booking.Status == BookingStatus.Pending)
            {
                booking.Reject();
                _bookings.UpdateBooking(booking);
                rejected = true;
            }

            if (rejected)
                _events.UpdateEvent(booking.EventId, ev => ev.ReleaseSeats());
        }
        finally
        {
            _processingSemaphore.Release();
        }
    }
}
