using Microsoft.Data.Sqlite;

namespace TarkovHelper.Services;

/// <summary>
/// Asks an open database which tables and columns it has. The schema of tarkov_data.db grows by
/// additions within a data format, so an older published database may lack a table or a column.
/// A service checks here before it reads one that may be missing.
/// <para>
/// The services reach these through <c>using static</c>, so a call reads as if the helper were
/// their own.
/// </para>
/// </summary>
internal static class SqliteSchema
{
    /// <summary>Whether the database has a table of this name. The case of the name counts.</summary>
    internal static async Task<bool> TableExistsAsync(SqliteConnection connection, string tableName)
    {
        var sql = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name";
        await using var cmd = new SqliteCommand(sql, connection);
        cmd.Parameters.AddWithValue("@name", tableName);
        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        return count > 0;
    }

    /// <summary>
    /// Whether the table has a column of this name, in any case. A table that does not exist has
    /// no columns, so the answer for it is false.
    /// </summary>
    internal static async Task<bool> ColumnExistsAsync(SqliteConnection connection, string tableName, string columnName)
    {
        var sql = "SELECT COUNT(*) FROM pragma_table_info(@table) WHERE name = @column COLLATE NOCASE";
        await using var cmd = new SqliteCommand(sql, connection);
        cmd.Parameters.AddWithValue("@table", tableName);
        cmd.Parameters.AddWithValue("@column", columnName);
        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        return count > 0;
    }
}
