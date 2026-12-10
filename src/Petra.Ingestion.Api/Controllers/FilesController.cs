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
    IFileStore fileStore) : ControllerBase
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

        buffer.Position = 0;
        var blobUri = await fileStore.UploadAsync(fileDto.ClientId, fileDto.FileId, buffer, ct);

        var internalFileId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        var receivedAt = DateTimeOffset.UtcNow;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.PaymentFiles.Add(new PaymentFileEntity
            {
                FileId = internalFileId,
                ClientId = fileDto.ClientId,
                ExternalFileId = fileDto.FileId,
                BlobUri = blobUri,
                Sha256 = sha256,
                ReceivedAt = receivedAt,
            });

            for (var i = 0; i < fileDto.Payments.Count; i++)
            {
                var p = fileDto.Payments[i];
                var paymentId = Guid.NewGuid();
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
                    EventId: Guid.NewGuid(),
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
                    OccurredAt = envelope.OccurredAt,
                    PublishedAt = null,
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct);
            return Problem(statusCode: 409, title: "Duplicate file",
                detail: "A file with this client+fileId, or this content hash, was already uploaded.");
        }

        return Accepted(new { fileId = internalFileId });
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

