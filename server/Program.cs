using Azure.Storage.Blobs;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Register BlobServiceClient with compatibility version V2024_05_04 for Azurite
builder.Services.AddSingleton(sp =>
{
    var connectionString = builder.Configuration.GetConnectionString("AzureBlobStorage");
    var options = new BlobClientOptions(BlobClientOptions.ServiceVersion.V2024_05_04);
    return new BlobServiceClient(connectionString ?? "UseDevelopmentStorage=true", options);
});

var app = builder.Build();

// Ensure Azure Blob Container exists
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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("AllowAll");

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
