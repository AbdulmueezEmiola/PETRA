namespace Petra.Infrastructure.Storage;

public interface IFileStore
{
    Task<string> UploadAsync(string clientId, string fileId, Stream content, CancellationToken ct);
}