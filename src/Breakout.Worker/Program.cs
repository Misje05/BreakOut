using Breakout.Infrastructure;
using Breakout.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddBreakoutData(builder.Configuration);
builder.Services.AddBreakoutScreening(builder.Configuration);
builder.Services.AddScoped<ScreeningJob>();
builder.Services.AddHostedService<ScreeningScheduler>();

var telegram = builder.Configuration.GetSection(TelegramOptions.Section).Get<TelegramOptions>();
if (telegram?.IsConfigured == true)
    builder.Services.AddHostedService<TelegramBotService>();

var host = builder.Build();
if (telegram?.IsConfigured != true)
    host.Services.GetRequiredService<ILogger<Program>>()
        .LogWarning("TELEGRAM_BOT_TOKEN is not set: alerts are only logged and stored in the database");

host.Run();
