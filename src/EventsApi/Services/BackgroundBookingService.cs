using EventsApi.DataAccess;

namespace EventsApi.Services;

public class BackgroundBookingService : BackgroundService
{
    private static readonly TimeSpan ProcessingDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly IBookingStore _bookings;
    private readonly ILogger<BackgroundBookingService> _logger;

    public BackgroundBookingService(IBookingStore bookings, ILogger<BackgroundBookingService> logger)
    {
        _bookings = bookings;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("BookingHostedService started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pending = _bookings.GetPendingBookings();

                foreach (var booking in pending)
                {
                    if (stoppingToken.IsCancellationRequested)
                        break;

                    _logger.LogInformation("Processing booking {BookingId}...", booking.Id);

                    await Task.Delay(ProcessingDelay, stoppingToken);

                    booking.Confirm();
                    _bookings.UpdateBooking(booking);

                    _logger.LogInformation(
                        "Booking {BookingId} processed: {Status} at {ProcessedAt}",
                        booking.Id, booking.Status, booking.ProcessedAt);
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

            await Task.Delay(PollInterval, stoppingToken);
        }

        _logger.LogInformation("BookingHostedService stopped.");
    }
}