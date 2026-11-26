using AgenteMcp.Core.Data;

namespace AgenteMcp.Tests;

public class SqlSafetyValidatorTests
{
    private readonly SqlSafetyValidator _validator = new(["dbo"]);

    [Theory]
    [InlineData("SELECT * FROM dbo.Suppliers")]
    [InlineData("SELECT TOP 5 Name FROM Suppliers ORDER BY AnnualSpendEur DESC")]
    [InlineData("""
        WITH expiring AS (
            SELECT SupplierId, MIN(EndDate) AS EndDate FROM dbo.Contracts
            WHERE EndDate <= '2027-03-31' GROUP BY SupplierId)
        SELECT s.Name, e.EndDate FROM expiring e JOIN dbo.Suppliers s ON s.SupplierId = e.SupplierId
        """)]
    [InlineData("SELECT COUNT(*) FROM dbo.Invoices WHERE Paid = 0;")]
    [InlineData("SELECT Name FROM dbo.Suppliers WHERE Name LIKE '%DROP TABLE%'")]
    public void Accepts_read_only_selects(string sql)
    {
        var result = _validator.Validate(sql);
        Assert.True(result.IsValid, result.Error);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("DELETE FROM dbo.Suppliers", "Only SELECT")]
    [InlineData("UPDATE dbo.Contracts SET ValueEur = 0", "Only SELECT")]
    [InlineData("DROP TABLE dbo.Suppliers", "Only SELECT")]
    [InlineData("EXEC sp_who", "Only SELECT")]
    [InlineData("SELECT 1; DELETE FROM dbo.Suppliers", "Exactly one statement")]
    [InlineData("SELECT * INTO dbo.Copy FROM dbo.Suppliers", "INTO")]
    [InlineData("SELECT * FROM sys.objects", "Schema 'sys'")]
    [InlineData("SELECT * FROM INFORMATION_SCHEMA.TABLES", "Schema 'INFORMATION_SCHEMA'")]
    [InlineData("SELECT * FROM OtherDb.dbo.Suppliers", "Cross-database")]
    [InlineData("SELECT * FROM OPENROWSET('SQLNCLI', 'Server=x;', 'SELECT 1') AS t", "External data")]
    [InlineData("SELECT * FROM OPENQUERY(LinkedSrv, 'SELECT 1')", "External data")]
    [InlineData("SELECT NEXT VALUE FOR dbo.Seq", "NEXT VALUE FOR")]
    [InlineData("SELECT * FROM", "Syntax error")]
    public void Rejects_unsafe_or_invalid_sql(string sql, string expectedError)
    {
        var result = _validator.Validate(sql);
        Assert.False(result.IsValid);
        Assert.Contains(expectedError, result.Error, StringComparison.OrdinalIgnoreCase);
    }
}
