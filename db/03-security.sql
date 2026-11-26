-- Least privilege without passwords: two database users WITHOUT LOGIN.
-- The server connects with Windows authentication and switches to these users with EXECUTE AS USER,
-- so the database itself enforces what each tool can do (see SqlImpersonation.cs).

IF USER_ID('mcp_reader') IS NULL CREATE USER mcp_reader WITHOUT LOGIN;
IF USER_ID('mcp_writer') IS NULL CREATE USER mcp_writer WITHOUT LOGIN;
GO

-- query_data / get_database_schema: read every table, nothing else.
ALTER ROLE db_datareader ADD MEMBER mcp_reader;
DENY INSERT, UPDATE, DELETE, EXECUTE, ALTER TO mcp_reader;
GO

-- create_request: look up contracts and insert review requests. No UPDATE, no DELETE.
GRANT SELECT ON dbo.Contracts TO mcp_writer;
GRANT SELECT ON dbo.Suppliers TO mcp_writer;
GRANT SELECT, INSERT ON dbo.ReviewRequests TO mcp_writer;
DENY UPDATE, DELETE ON dbo.ReviewRequests TO mcp_writer;
GO
