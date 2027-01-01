using Microsoft.Data.SqlClient;

namespace Petra.DbGrants;

public static class GrantApplier
{
    // Safe to repeat. A user whose identity was deleted and recreated keeps its
    // name but has an old SID, so it is replaced.
    //
    // The explicit SID (the identity's client ID) with TYPE = E spares SQL a
    // directory lookup, which would need permissions in the tenant. Only Azure SQL
    // (engine edition 5) accepts it, so elsewhere the user has no login: enough to
    // test its permissions with EXECUTE AS.
    private const string ApplySql = """
        DECLARE @user sysname = QUOTENAME(@name), @sql nvarchar(max);

        IF SERVERPROPERTY('EngineEdition') = 5
           AND EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @name AND sid <> @sid)
        BEGIN
            SET @sql = N'DROP USER ' + @user;
            EXEC (@sql);
        END;

        IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @name)
        BEGIN
            SET @sql = N'CREATE USER ' + @user + IIF(SERVERPROPERTY('EngineEdition') = 5,
                N' WITH SID = ' + CONVERT(nvarchar(100), @sid, 1) + N', TYPE = E',
                N' WITHOUT LOGIN');
            EXEC (@sql);
        END;

        SET @sql = N'ALTER ROLE db_datareader ADD MEMBER ' + @user;
        EXEC (@sql);

        SET @sql = N'ALTER ROLE db_datawriter ' + IIF(@canWrite = 1, N'ADD', N'DROP') + N' MEMBER ' + @user;
        IF @canWrite = 1 OR IS_ROLEMEMBER('db_datawriter', @name) = 1
            EXEC (@sql);
        """;

    public static async Task ApplyAsync(SqlConnection connection, DbGrant grant, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        // A constant; the values are parameters, and the name goes through QUOTENAME.
        // nosemgrep: csharp.lang.security.sqli.csharp-sqli.csharp-sqli
        command.CommandText = ApplySql;
        command.Parameters.AddWithValue("@name", grant.UserName);
        command.Parameters.Add("@sid", System.Data.SqlDbType.VarBinary, 16).Value = grant.ClientId.ToByteArray();
        command.Parameters.AddWithValue("@canWrite", grant.Access == DbAccess.ReadWrite);
        await command.ExecuteNonQueryAsync(ct);
    }
}
