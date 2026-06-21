using Microsoft.AspNetCore.Mvc;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class BlobController : ControllerBase
{
    private readonly BlobServiceClient _blobServiceClient;
    private readonly ILogger<BlobController> _logger;
    private const string ContainerName = "chess-assets";

    public BlobController(BlobServiceClient blobServiceClient, ILogger<BlobController> logger)
    {
        _blobServiceClient = blobServiceClient;
        _logger = logger;
    }

    private BlobContainerClient GetContainerClient()
    {
        return _blobServiceClient.GetBlobContainerClient(ContainerName);
    }

    [HttpGet("list")]
    public async Task<IActionResult> ListBlobs()
    {
        try
        {
            var containerClient = GetContainerClient();
            var blobList = new List<object>();

            await foreach (BlobItem blobItem in containerClient.GetBlobsAsync())
            {
                var downloadUrl = $"{GetRequestScheme()}://{Request.Host}/api/Blob/download/{Uri.EscapeDataString(blobItem.Name)}";
                blobList.Add(new
                {
                    Name = blobItem.Name,
                    Size = blobItem.Properties.ContentLength,
                    ContentType = blobItem.Properties.ContentType,
                    LastModified = blobItem.Properties.LastModified,
                    Url = downloadUrl
                });
            }

            return Ok(blobList);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listing blobs.");
            return StatusCode(500, new { Message = "Failed to list files.", Details = ex.Message });
        }
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadFile([FromForm] IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { Message = "No file uploaded or file is empty." });
        }

        try
        {
            var containerClient = GetContainerClient();

            var fileName = Path.GetFileName(file.FileName);
            var blobClient = containerClient.GetBlobClient(fileName);

            _logger.LogInformation("Uploading file {FileName} to container {ContainerName}", fileName, ContainerName);

            using (var stream = file.OpenReadStream())
            {
                var options = new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = file.ContentType }
                };
                await blobClient.UploadAsync(stream, options);
            }

            var downloadUrl = $"{GetRequestScheme()}://{Request.Host}/api/Blob/download/{Uri.EscapeDataString(fileName)}";
            return Ok(new
            {
                Message = "File uploaded successfully.",
                FileName = fileName,
                Url = downloadUrl,
                Size = file.Length,
                ContentType = file.ContentType
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error uploading file {FileName}.", file.FileName);
            return StatusCode(500, new { Message = "Failed to upload file.", Details = ex.Message });
        }
    }

    [HttpGet("download/{fileName}")]
    public async Task<IActionResult> DownloadFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return BadRequest(new { Message = "File name is required." });
        }

        try
        {
            var containerClient = GetContainerClient();
            var blobClient = containerClient.GetBlobClient(fileName);

            if (!await blobClient.ExistsAsync())
            {
                return NotFound(new { Message = $"File '{fileName}' was not found." });
            }

            var downloadInfo = await blobClient.DownloadContentAsync();
            var stream = downloadInfo.Value.Content.ToStream();
            var contentType = downloadInfo.Value.Details.ContentType ?? "application/octet-stream";

            return File(stream, contentType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error downloading file {FileName}.", fileName);
            return StatusCode(500, new { Message = "Failed to download file.", Details = ex.Message });
        }
    }

    [HttpDelete("delete/{fileName}")]
    public async Task<IActionResult> DeleteFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return BadRequest(new { Message = "File name is required." });
        }

        try
        {
            var containerClient = GetContainerClient();
            var blobClient = containerClient.GetBlobClient(fileName);

            var deleted = await blobClient.DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots);

            if (!deleted)
            {
                return NotFound(new { Message = $"File '{fileName}' was not found or already deleted." });
            }

            return Ok(new { Message = $"File '{fileName}' deleted successfully." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting file {FileName}.", fileName);
            return StatusCode(500, new { Message = "Failed to delete file.", Details = ex.Message });
        }
    }

    private string GetRequestScheme()
    {
        if (Request.Headers.TryGetValue("X-Forwarded-Proto", out var proto))
        {
            return proto.ToString();
        }
        return Request.Scheme;
    }
}
