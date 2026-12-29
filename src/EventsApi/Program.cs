using EventsApi.DataAccess;
using EventsApi.Middleware;
using EventsApi.Services;

var builder = WebApplication.CreateBuilder(args);



builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<InMemoryDataStore>();
builder.Services.AddSingleton<IEventStore>(sp => sp.GetRequiredService<InMemoryDataStore>());
builder.Services.AddSingleton<IBookingStore>(sp => sp.GetRequiredService<InMemoryDataStore>());
builder.Services.AddSingleton<IEventService, EventService>();
builder.Services.AddSingleton<IBookingService, BookingService>();
builder.Services.AddHostedService<BackgroundBookingService>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStatusCodePages();
app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();

app.Run();
