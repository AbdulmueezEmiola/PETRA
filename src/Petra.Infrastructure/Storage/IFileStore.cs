namespace Petra.Infrastructure.Storage;

public interface IFileStore
{
    /// <summary>Composes the blob's URI for <paramref name="blobPath"/> without any network call.</summary>
    string GetUri(string blobPath);

    Task UploadAsync(string blobPath, Stream content, CancellationToken ct);
}