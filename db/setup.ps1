# Creates the "agentemcp" database and runs the scripts in order.
# Uses only what ships with Windows PowerShell 5.1 (System.Data.SqlClient): no sqlcmd needed.
#
#   .\db\setup.ps1                                  # LocalDB
#   .\db\setup.ps1 -Server ".\SQLEXPRESS"           # SQL Server Express
param(
    [string]$Server = "(localdb)\MSSQLLocalDB",
    [string]$Database = "agentemcp"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Data

function Invoke-SqlBatches([string]$connectionString, [string]$sql) {
    $connection = New-Object System.Data.SqlClient.SqlConnection $connectionString
    $connection.Open()
    try {
        # Split on GO lines, as sqlcmd does.
        foreach ($batch in [regex]::Split($sql, '^\s*GO\s*$', 'Multiline')) {
            if ($batch.Trim()) {
                $command = $connection.CreateCommand()
                $command.CommandText = $batch
                $command.CommandTimeout = 120
                [void]$command.ExecuteNonQuery()
            }
        }
    }
    finally { $connection.Close() }
}

$master = "Server=$Server;Database=master;Integrated Security=True;"
Invoke-SqlBatches $master "IF DB_ID(N'$Database') IS NULL CREATE DATABASE [$Database];"
Write-Host "Database $Database ready on $Server"

$db = "Server=$Server;Database=$Database;Integrated Security=True;"
foreach ($script in Get-ChildItem -Path $PSScriptRoot -Filter "0*.sql" | Sort-Object Name) {
    Write-Host "Running $($script.Name)..."
    Invoke-SqlBatches $db (Get-Content $script.FullName -Raw -Encoding UTF8)
}
Write-Host "Done."
