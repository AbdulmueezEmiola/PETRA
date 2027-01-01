namespace Petra.DbGrants;

public enum DbAccess
{
    Read,
    ReadWrite,
}

/// <summary>One app identity's database access, written as <c>name=clientId:read|readwrite</c>.</summary>
public sealed record DbGrant(string UserName, Guid ClientId, DbAccess Access)
{
    public static IReadOnlyList<DbGrant> ParseAll(string value) =>
        value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Parse)
            .ToList();

    private static DbGrant Parse(string entry)
    {
        if (entry.Split('=', ':') is [{ Length: > 0 } name, var id, var access]
            && Guid.TryParse(id, out var clientId))
        {
            switch (access)
            {
                case "read": return new(name, clientId, DbAccess.Read);
                case "readwrite": return new(name, clientId, DbAccess.ReadWrite);
            }
        }

        throw new FormatException($"Invalid grant '{entry}'. Expected name=clientId:read or name=clientId:readwrite.");
    }
}
