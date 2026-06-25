using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.State;
using Server.Hubs;

var builder = WebApplication.CreateBuilder(args);

// Configure CORS to support SignalR credentials
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSignalR();

// Database Context Factory registration to support transient lifetimes in SignalR WebSockets
builder.Services.AddDbContextFactory<ChessDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// BlobServiceClient registration
builder.Services.AddSingleton(sp =>
{
    var connectionString = builder.Configuration.GetConnectionString("AzureBlobStorage");
    var options = new BlobClientOptions(BlobClientOptions.ServiceVersion.V2024_05_04);
    return new BlobServiceClient(connectionString ?? "UseDevelopmentStorage=true", options);
});

// Singleton Game State registries and hosted background matchmaking service
builder.Services.AddSingleton<GameRoomRepository>();
builder.Services.AddSingleton<MatchmakingRegistry>();
builder.Services.AddHostedService<MatchmakingService>();

var app = builder.Build();

// Ensure PostgreSQL database is created and seeded
try
{
    using (var scope = app.Services.CreateScope())
    {
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ChessDbContext>>();
        using (var db = factory.CreateDbContext())
        {
            db.Database.EnsureCreated();
        }
    }
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Failed to initialize PostgreSQL database.");
}

// Initialize Azure Blob Storage Container
try
{
    var blobServiceClient = app.Services.GetRequiredService<BlobServiceClient>();
    var containerClient = blobServiceClient.GetBlobContainerClient("chess-assets");
    containerClient.CreateIfNotExists(Azure.Storage.Blobs.Models.PublicAccessType.None);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Failed to initialize Azure Blob Container 'chess-assets'.");
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("AllowAll");

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
app.MapHub<GameHub>("/hubs/game");

app.Run();

