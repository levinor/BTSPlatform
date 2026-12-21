using BTSPlatform.Application.Abstractions.MachineLearning;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Providers;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.MachineLearning;
using BTSPlatform.Infrastructure.Integrations.MarketData;
using BTSPlatform.Infrastructure.Integrations.Providers;
using BTSPlatform.Infrastructure.Integrations.Trading;
using BTSPlatform.Infrastructure.Services;
using BTSPlatform.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ExternalProvidersOptions>(configuration.GetSection(ExternalProvidersOptions.SectionName));
        services.Configure<MachineLearningOptions>(configuration.GetSection(MachineLearningOptions.SectionName));
        services.Configure<SimulationModeOptions>(configuration.GetSection(SimulationModeOptions.SectionName));

        // Validated at startup: a wrong value (e.g. 5.0 meaning 5 %) stops the API with a clear message.
        services.AddOptions<TradingDecisionOptions>()
            .Bind(configuration.GetSection(TradingDecisionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<TradingDecisionOptions>, TradingDecisionOptionsValidator>();
        services.AddOptions<RiskOptions>()
            .Bind(configuration.GetSection(RiskOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RiskOptions>, RiskOptionsValidator>();
        services.AddOptions<FeeOptions>()
            .Bind(configuration.GetSection(FeeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<FeeOptions>, FeeOptionsValidator>();
        services.Configure<BacktestReadinessOptions>(options =>
        {
            configuration.GetSection(BacktestReadinessOptions.SectionName).Bind(options);

            var activeProfile = configuration["BacktestReadinessProfiles:ActiveProfile"];
            if (string.IsNullOrWhiteSpace(activeProfile))
            {
                activeProfile = "Conservative";
            }

            var profileSection = configuration.GetSection($"BacktestReadinessProfiles:{activeProfile}");
            if (profileSection.Exists())
            {
                profileSection.Bind(options);
            }
        });

        services.AddMemoryCache();
        services.AddHttpClient("CoinGecko", (serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<ExternalProvidersOptions>>().Value;
            client.BaseAddress = new Uri(options.CoinGeckoBaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BTSPlatform/1.0");
        });
        services.AddHttpClient("BinanceMarketData", (serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<ExternalProvidersOptions>>().Value;
            client.BaseAddress = new Uri(options.BinanceBaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BTSPlatform/1.0");
        });

        var connectionString = configuration.GetConnectionString("Postgres")
            ?? Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "PostgreSQL connection string is not configured. Use ConnectionStrings__Postgres or POSTGRES_CONNECTION_STRING.");
        }

        services.AddDbContext<BTSPlatformDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "bts");
            }));

        services.AddScoped<ITradingSimulationRepository, TradingSimulationRepository>();
        services.AddScoped<ITradeRepository, TradeRepository>();
        services.AddScoped<IPositionRepository, PositionRepository>();
        services.AddScoped<IPredictionRepository, PredictionRepository>();
        services.AddScoped<ISignalRepository, SignalRepository>();
        services.AddScoped<IMarketDataRepository, MarketDataRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();

        services.AddSingleton<StubMarketDataProvider>();
        services.AddSingleton<BinanceMarketDataProvider>();
        services.AddSingleton<CoinGeckoMarketDataProvider>();
        services.AddSingleton<NoOpMachineLearningSignalProvider>();
        services.AddSingleton<MarketMomentumMachineLearningSignalProvider>();
        services.AddSingleton<IMarketDataProvider>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<ExternalProvidersOptions>>().Value;
            if (options.MarketDataProvider.Equals("Binance", StringComparison.OrdinalIgnoreCase))
            {
                return serviceProvider.GetRequiredService<BinanceMarketDataProvider>();
            }

            if (options.MarketDataProvider.Equals("CoinGecko", StringComparison.OrdinalIgnoreCase))
            {
                return serviceProvider.GetRequiredService<CoinGeckoMarketDataProvider>();
            }

            return serviceProvider.GetRequiredService<StubMarketDataProvider>();
        });
        services.AddSingleton<IMachineLearningSignalProvider>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<MachineLearningOptions>>().Value;
            return options.Provider.Equals("NoOp", StringComparison.OrdinalIgnoreCase)
                ? serviceProvider.GetRequiredService<NoOpMachineLearningSignalProvider>()
                : serviceProvider.GetRequiredService<MarketMomentumMachineLearningSignalProvider>();
        });
        services.AddScoped<ITradingDecisionEngine, IndicatorBasedTradingDecisionEngine>();
        services.AddScoped<SimulationTradeExecutionGateway>();
        services.AddScoped<PaperTradeExecutionGateway>();
        services.AddScoped<BinanceTradeExecutionGateway>();
        services.AddScoped<ITradeExecutionGateway>(serviceProvider =>
        {
            var simulationOptions = serviceProvider.GetRequiredService<IOptions<SimulationModeOptions>>().Value;
            if (simulationOptions.Enabled)
            {
                return serviceProvider.GetRequiredService<SimulationTradeExecutionGateway>();
            }

            var options = serviceProvider.GetRequiredService<IOptions<TradingDecisionOptions>>().Value;
            return options.ExecutionProvider.Equals("Binance", StringComparison.OrdinalIgnoreCase)
                ? serviceProvider.GetRequiredService<BinanceTradeExecutionGateway>()
                : serviceProvider.GetRequiredService<PaperTradeExecutionGateway>();
        });
        services.AddScoped<ITradingEngine, SimulatedTradingEngine>();
        services.AddHostedService<SimulationRunnerService>();

        services.AddSingleton<IExchangeProvider, BinanceExchangeProvider>();
        services.AddSingleton<IExchangeProvider, CoinbaseExchangeProvider>();
        services.AddSingleton<IExchangeProviderRegistry, ExchangeProviderRegistry>();

        return services;
    }
}