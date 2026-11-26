-- Fictional companies and contracts. Any resemblance to real companies is coincidental.

INSERT INTO dbo.Suppliers (Name, VatNumber, Category, City, Country, ContactEmail, RiskRating) VALUES
 (N'Nimbus Cloud Services S.r.l.',   'IT10000000001', N'IT Services',          N'Milano',  'IT', 'contratti@nimbus.example',     'Low'),
 (N'Orsa Logistica S.p.A.',          'IT10000000002', N'Logistics',            N'Torino',  'IT', 'legal@orsa.example',           'Medium'),
 (N'Lumen Facility Management',      'IT10000000003', N'Facility Management',  N'Roma',    'IT', 'info@lumenfm.example',         'Low'),
 (N'Quarzo Security S.r.l.',         'IT10000000004', N'Cybersecurity',        N'Bologna', 'IT', 'sales@quarzo.example',         'Low'),
 (N'Delta Print & Office',           'IT10000000005', N'Office Supplies',      N'Padova',  'IT', 'ordini@deltaprint.example',    'Low'),
 (N'Verdi Energia S.p.A.',           'IT10000000006', N'Energy',               N'Genova',  'IT', 'b2b@verdienergia.example',     'Medium'),
 (N'Kappa Consulting Group',         'IT10000000007', N'Consulting',           N'Milano',  'IT', 'partners@kappa.example',       'Medium'),
 (N'Helios Telecom S.p.A.',          'IT10000000008', N'Telecommunications',   N'Napoli',  'IT', 'business@helios.example',      'High'),
 (N'Brenner Data GmbH',              'DE20000000009', N'IT Services',          N'München', 'DE', 'vertrag@brenner.example',      'Low'),
 (N'Atlante Catering S.r.l.',        'IT10000000010', N'Catering',             N'Firenze', 'IT', 'commerciale@atlante.example',  'Medium'),
 (N'Sirio Software Labs',            'IT10000000011', N'Software Licenses',    N'Torino',  'IT', 'licensing@sirio.example',      'Low'),
 (N'Iberia Freight S.L.',            'ES30000000012', N'Logistics',            N'Madrid',  'ES', 'contracts@iberiafreight.example', 'High');

INSERT INTO dbo.Contracts (ContractCode, SupplierId, Title, StartDate, EndDate, AnnualValueEur, AutoRenewal, NoticePeriodDays, Status, DocumentName) VALUES
 ('CTR-2023-001',  1, N'Hosting e servizi cloud gestiti',            '2023-12-01', '2026-11-30', 480000.00, 1,  90, 'Active',  N'CTR-2023-001.md'),
 ('CTR-2024-002',  2, N'Trasporto merci nazionale',                  '2024-01-15', '2027-01-14', 820000.00, 0,  60, 'Active',  N'CTR-2024-002.md'),
 ('CTR-2022-003',  3, N'Pulizie e manutenzione sedi',                '2022-03-01', '2027-02-28', 260000.00, 1, 120, 'Active',  N'CTR-2022-003.md'),
 ('CTR-2024-004',  4, N'SOC as a Service',                           '2024-04-01', '2027-03-31', 350000.00, 0,  90, 'Active',  N'CTR-2024-004.md'),
 ('CTR-2023-005',  5, N'Fornitura cancelleria e stampanti',          '2023-06-01', '2026-12-31',  45000.00, 1,  30, 'Active',  N'CTR-2023-005.md'),
 ('CTR-2021-006',  6, N'Fornitura energia elettrica',                '2021-01-01', '2027-03-15', 610000.00, 1, 180, 'Active',  N'CTR-2021-006.md'),
 ('CTR-2025-007',  7, N'Consulenza trasformazione digitale',         '2025-02-01', '2027-07-31', 300000.00, 0,  60, 'Active',  N'CTR-2025-007.md'),
 ('CTR-2023-008',  8, N'Connettività e telefonia aziendale',         '2023-09-01', '2027-02-15', 190000.00, 1,  90, 'Active',  N'CTR-2023-008.md'),
 ('CTR-2024-009',  9, N'Backup e disaster recovery',                 '2024-07-01', '2027-06-30', 210000.00, 0,  90, 'Active',  N'CTR-2024-009.md'),
 ('CTR-2024-010', 10, N'Servizio mensa aziendale',                   '2024-09-01', '2027-08-31', 150000.00, 1,  60, 'Active',  N'CTR-2024-010.md'),
 ('CTR-2025-011', 11, N'Licenze software gestionale',                '2025-01-01', '2027-12-31', 125000.00, 1,  60, 'Active',  N'CTR-2025-011.md'),
 ('CTR-2022-012', 12, N'Trasporto internazionale Spagna-Italia',     '2022-05-01', '2026-04-30', 400000.00, 0,  60, 'Expired', N'CTR-2022-012.md'),
 ('CTR-2026-013', 12, N'Trasporto internazionale Spagna-Italia (rinnovo)', '2026-05-01', '2027-04-30', 430000.00, 0, 60, 'Active', N'CTR-2026-013.md'),
 ('CTR-2025-014',  1, N'Licenze e supporto piattaforma dati',        '2025-03-01', '2028-02-29', 220000.00, 0,  90, 'Active',  N'CTR-2025-014.md'),
 ('CTR-2024-015',  2, N'Magazzino conto terzi',                      '2024-03-01', '2026-02-28',  95000.00, 0,  30, 'Terminated', N'CTR-2024-015.md');

-- Monthly invoices for 2026 (deterministic, generated set-based).
WITH months AS (
    SELECT CAST('2026-01-01' AS date) AS M
    UNION ALL SELECT DATEADD(month, 1, M) FROM months WHERE M < '2026-09-01'
)
INSERT INTO dbo.Invoices (ContractId, InvoiceNumber, InvoiceDate, DueDate, AmountEur, Paid)
SELECT c.ContractId,
       CONCAT('INV-', c.ContractCode, '-', FORMAT(m.M, 'yyyyMM')),
       m.M,
       DATEADD(day, 60, m.M),
       ROUND(c.AnnualValueEur / 12.0 * (0.9 + (c.ContractId * 7 + MONTH(m.M) * 3) % 21 / 100.0), 2),
       CASE WHEN DATEADD(day, 60, m.M) < '2026-10-01' OR (c.ContractId + MONTH(m.M)) % 5 <> 0 THEN 1 ELSE 0 END
FROM dbo.Contracts c
JOIN months m ON m.M BETWEEN c.StartDate AND c.EndDate
WHERE c.Status <> 'Draft';
GO
