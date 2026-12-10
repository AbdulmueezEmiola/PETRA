namespace Petra.Ingestion.Api.Files;

public interface IFileStatusService
{
    Task<FileStatus?> GetAsync(Guid fileId, CancellationToken ct);
}