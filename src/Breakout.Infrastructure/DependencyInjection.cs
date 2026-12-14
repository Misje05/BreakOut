using System.Net;
using Breakout.Core;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.MarketData;
using Breakout.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Telegram.Bot;

namespace Breakout.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Database, options and time. Used by both api and worker.</summary>
    public static IServiceCollection AddBreakoutData(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Default")
                 ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
        services.AddDbContext<BreakoutDbContext>(o => o.UseNpgsql(cs));
        services.AddSingleton(TimeProvider.System);
        services.Configure<TelegramOptions>(config.GetSection(TelegramOptions.Section));
        services.Configure<MarketDataOptions>(config.GetSection(MarketDataOptions.Section));
        services.Configure<ScreeningOptions>(config.GetSection(ScreeningOptions.Section));
        return services;
    }

    /// <summary>Market data provider, updater and notifier. Used by the worker.</summary>
    public static IServiceCollection AddBreakoutScreening(this IServiceCollection services, IConfiguration config)
    {
        var md = config.GetSection(MarketDataOptions.Section).Get<MarketDataOptions>() ?? new MarketDataOptions();
        switch (md.Provider.Trim().ToLowerInvariant())
        {
            case "eodhd":
                if (string.IsNullOrWhiteSpace(md.ApiKey))
                    throw new InvalidOperationException("MARKETDATA_PROVIDER=eodhd requires EODHD_API_KEY in .env.");
                services.AddSingleton(sp => new ApiCallBudget(md.DailyCallLimit, sp.GetRequiredService<TimeProvider>()));
                services.AddHttpClient<IMarketDataProvider, EodhdMarketDataProvider>(c =>
                    {
                        c.Timeout = TimeSpan.FromSeconds(30);
                        c.DefaultRequestHeaders.UserAgent.ParseAdd("Breakout/0.1");
                    })
                    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
                    // Request URLs contain the API key: never let HttpClient log them.
                    .RemoveAllLoggers();
                break;
            case "csv":
                services.AddSingleton<IMarketDataProvider, CsvMarketDataProvider>();
                break;
            case "demo":
                services.AddSingleton<IMarketDataProvider, DemoMarketDataProvider>();
                break;
            default:
                throw new InvalidOperationException($"Unknown MarketData:Provider '{md.Provider}'. Use 'demo', 'csv' or 'eodhd'.");
        }

        services.AddScoped<MarketDataUpdater>();
        services.AddSingleton<KeyFiguresFile>();

        var telegram = config.GetSection(TelegramOptions.Section).Get<TelegramOptions>() ?? new TelegramOptions();
        if (telegram.IsConfigured)
        {
            services.AddSingleton<ITelegramBotClient>(sp =>
                new TelegramBotClient(sp.GetRequiredService<IOptions<TelegramOptions>>().Value.BotToken!));
            services.AddSingleton<INotifier, TelegramNotifier>();
        }
        else
        {
            services.AddSingleton<INotifier, LogNotifier>();
        }
        return services;
    }
}
