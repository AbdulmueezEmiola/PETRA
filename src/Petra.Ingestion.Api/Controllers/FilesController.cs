using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Petra.Contracts.Events;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.Infrastructure.Storage;
using Petra.Ingestion.Api.Files;
using Petra.Ingestion.Api.Ingestion;

namespace Petra.Ingestion.Api.Controllers;

[ApiController]
[Route("api/files")]
public sealed class FilesController(
    PetraDbContext db,
    PaymentFileParser parser,
    IFileStore fileStore,
    ILogger<FilesController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [HttpPost]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> Upload(CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        var sha256 = Convert.ToHexString(await SHA256.HashDataAsync(buffer, ct));
        buffer.Position = 0;

        var parse = parser.Parse(buffer);
        if (parse.Errors.Count > 0)
        {
            return Problem(statusCode: 400, title: "Invalid file",
                detail: string.Join("; ", parse.Errors));
        }
        var fileDto = parse.File!;

        var blobPath = BlobFileStore.PathFor(sha256);
        var blobUri = fileStore.GetUri(blobPath);

        var internalFileId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        var receivedAt = DateTimeOffset.UtcNow;

        // Fixed before the transaction so that a retry writes the same rows.
        var rowIds = fileDto.Payments
            .Select(_ => (PaymentId: Guid.NewGuid(), EventId: Guid.NewGuid()))
            .ToList();

        PaymentFileEntity fileEntity;
        try
        {
            fileEntity = await db.ExecuteInRetryableTransactionAsync(
                async token =>
                {
                    // Entities are built per attempt: a failed one leaves behind
                    // database-generated values (Outbox.Sequence) that can't be re-inserted.
                    var file = new PaymentFileEntity
                    {
                        FileId = internalFileId,
                        ClientId = fileDto.ClientId,
                        ExternalFileId = fileDto.FileId,
                        BlobUri = blobUri,
                        Sha256 = sha256,
                        ReceivedAt = receivedAt,
                    };
                    db.PaymentFiles.Add(file);

                    for (var i = 0; i < fileDto.Payments.Count; i++)
                    {
                        var p = fileDto.Payments[i];
                        var (paymentId, eventId) = rowIds[i];
                        db.Payments.Add(new PaymentEntity
                        {
                            PaymentId = paymentId,
                            FileId = internalFileId,
                            Seq = i + 1,
                            EndToEndId = p.EndToEndId,
                            DebtorIban = p.DebtorIban,
                            CreditorIban = p.CreditorIban,
                            Amount = p.Amount,
                            Currency = p.Currency,
                            ValueDate = p.ValueDate,
                            Status = "Received",
                        });

                        var envelope = new EventEnvelope<PaymentReceived>(
                            EventId: eventId,
                            Type: EventTypes.PaymentReceived,
                            Version: 1,
                            OccurredAt: DateTimeOffset.UtcNow,
                            CorrelationId: correlationId,
                            PaymentId: paymentId,
                            Data: new PaymentReceived(paymentId));

                        db.Outbox.Add(new OutboxEntity
                        {
                            EventId = envelope.EventId,
                            Topic = EventTypes.PaymentReceived,
                            Key = paymentId.ToString(),
                            Payload = JsonSerializer.Serialize(envelope, JsonOptions),
                            TraceContext = System.Diagnostics.Activity.Current?.Id,
                            OccurredAt = envelope.OccurredAt,
                            PublishedAt = null,
                        });
                    }

                    await db.SaveChangesAsync(token);
                    return file;
                },
                shouldCommit: _ => true,
                wasCommitted: token => db.PaymentFiles.AnyAsync(f => f.FileId == internalFileId, token),
                ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Problem(statusCode: 409, title: "Duplicate file",
                detail: "A file with this client+fileId, or this content hash, was already uploaded.");
        }

        await TryArchiveAsync(fileEntity, blobPath, buffer, ct);

        return Accepted(new { fileId = internalFileId });
    }

    private async Task TryArchiveAsync(PaymentFileEntity fileEntity, string blobPath, Stream content, CancellationToken ct)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                content.Position = 0;
                await fileStore.UploadAsync(blobPath, content, ct);
                fileEntity.ArchivedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning(ex,
                    "Blob archive attempt {Attempt} failed for file {FileId} ({BlobPath})",
                    attempt, fileEntity.FileId, blobPath);
                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Blob archive failed permanently for file {FileId} ({BlobPath}); original file will not be archived",
                    fileEntity.FileId, blobPath);
            }
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, [FromServices] IFileStatusService service, CancellationToken ct)
    {
        var status = await service.GetAsync(id, ct);
        return status is null ? NotFound() : Ok(status);
    }
    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        // SQL Server unique/primary-key violations: 2627 (PK/unique constraint), 2601 (unique index)
        return ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 };
    }
}

