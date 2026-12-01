using Microsoft.Data.SqlClient;

namespace WanderSignal.Data;

/// <summary>
/// Creates open SQL Server connections. Connection pooling is automatic, so opening one per
/// operation (inside a "using" block) is the normal, efficient pattern; same as ADO.NET in .NET Framework.
/// </summary>
public sealed class SqlConnectionFactory(string connectionString)
{
    public string ConnectionString => connectionString;

    public async Task<SqlConnection> OpenAsync(CancellationToken ct = default)
    {
        var cn = new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        return cn;
    }
}
