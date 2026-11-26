-- AgenteMCP - procurement database (fictional data only).
-- Run with db/setup.ps1 (SQL Server Express / LocalDB), or manually in the "agentemcp" database.

IF OBJECT_ID('dbo.ReviewRequests', 'U') IS NOT NULL DROP TABLE dbo.ReviewRequests;
IF OBJECT_ID('dbo.Invoices', 'U') IS NOT NULL DROP TABLE dbo.Invoices;
IF OBJECT_ID('dbo.Contracts', 'U') IS NOT NULL DROP TABLE dbo.Contracts;
IF OBJECT_ID('dbo.Suppliers', 'U') IS NOT NULL DROP TABLE dbo.Suppliers;
GO

CREATE TABLE dbo.Suppliers (
    SupplierId      int            IDENTITY(1,1) PRIMARY KEY,
    Name            nvarchar(200)  NOT NULL,
    VatNumber       varchar(20)    NOT NULL UNIQUE,
    Category        nvarchar(100)  NOT NULL,  -- e.g. 'IT Services', 'Logistics', 'Facility Management'
    City            nvarchar(100)  NOT NULL,
    Country         char(2)        NOT NULL,
    ContactEmail    nvarchar(200)  NULL,
    RiskRating      varchar(10)    NOT NULL CHECK (RiskRating IN ('Low', 'Medium', 'High'))
);

CREATE TABLE dbo.Contracts (
    ContractId        int            IDENTITY(1,1) PRIMARY KEY,
    ContractCode      varchar(20)    NOT NULL UNIQUE,   -- matches the document name in the RAG index
    SupplierId        int            NOT NULL REFERENCES dbo.Suppliers(SupplierId),
    Title             nvarchar(300)  NOT NULL,
    StartDate         date           NOT NULL,
    EndDate           date           NOT NULL,
    AnnualValueEur    decimal(12,2)  NOT NULL,
    AutoRenewal       bit            NOT NULL,
    NoticePeriodDays  int            NOT NULL,          -- days before EndDate to send cancellation
    Status            varchar(20)    NOT NULL CHECK (Status IN ('Active', 'Expired', 'Terminated', 'Draft')),
    DocumentName      nvarchar(200)  NOT NULL           -- file in the document store (days 3-4)
);

CREATE TABLE dbo.Invoices (
    InvoiceId      int            IDENTITY(1,1) PRIMARY KEY,
    ContractId     int            NOT NULL REFERENCES dbo.Contracts(ContractId),
    InvoiceNumber  varchar(30)    NOT NULL UNIQUE,
    InvoiceDate    date           NOT NULL,
    DueDate        date           NOT NULL,
    AmountEur      decimal(12,2)  NOT NULL,
    Paid           bit            NOT NULL
);

-- Written by the create_request tool (the only table the agent can write to).
CREATE TABLE dbo.ReviewRequests (
    RequestId      int            IDENTITY(1,1) PRIMARY KEY,
    ContractId     int            NOT NULL REFERENCES dbo.Contracts(ContractId),
    Title          nvarchar(200)  NOT NULL,
    Description    nvarchar(2000) NOT NULL,
    Priority       varchar(10)    NOT NULL CHECK (Priority IN ('Low', 'Normal', 'High')),
    Status         varchar(20)    NOT NULL DEFAULT 'Open' CHECK (Status IN ('Open', 'InProgress', 'Closed')),
    CreatedAtUtc   datetime2(0)   NOT NULL DEFAULT SYSUTCDATETIME(),
    CreatedBy      sysname        NOT NULL DEFAULT USER_NAME()
);

-- At most one open request per contract: makes create_request idempotent at the database level.
CREATE UNIQUE INDEX UX_ReviewRequests_OpenPerContract ON dbo.ReviewRequests(ContractId) WHERE Status = 'Open';

CREATE INDEX IX_Contracts_EndDate ON dbo.Contracts(EndDate) INCLUDE (SupplierId, AnnualValueEur, Status);
CREATE INDEX IX_Invoices_ContractId ON dbo.Invoices(ContractId);
GO
