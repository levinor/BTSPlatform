using BTSPlatform.API.Endpoints;
using BTSPlatform.Application;
using BTSPlatform.Infrastructure;
using BTSPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options =>
{
	options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// ── Auto-migrate on startup (set MIGRATE_ON_STARTUP=true in Azure App Service) ─
if (app.Configuration.GetValue<bool>("MIGRATE_ON_STARTUP") ||
    app.Environment.IsDevelopment())
{
	using var scope = app.Services.CreateScope();
	var db = scope.ServiceProvider.GetRequiredService<BTSPlatformDbContext>();
	await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
	app.UseSwagger();
	app.UseSwaggerUI();
}

// Expose Swagger in production when explicitly enabled
if (app.Configuration.GetValue<bool>("EnableSwagger"))
{
	app.UseSwagger();
	app.UseSwaggerUI();
}

app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapGet("/api/v1/health", () => Results.Ok(new
{
	Status = "Healthy",
	TimestampUtc = DateTime.UtcNow,
	Service = "BTSPlatform.API"
}));

app.MapSimulationEndpoints();
app.MapTradingDataEndpoints();

app.Run();
