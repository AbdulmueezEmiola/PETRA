using System.Security.Cryptography;
using System.Text;

namespace Petra.Contracts.Events;

public static class EventIdDeriver
{
    public static Guid Derive(Guid subjectId, string eventType)
    {
        var input = Encoding.UTF8.GetBytes($"{subjectId:N}:{eventType}");
        var hash = SHA256.HashData(input);
        return new Guid(hash.AsSpan(0, 16));
    }
}