CREATE TABLE dbo.DailyReceptionCounts
(
    ReportDate date NOT NULL PRIMARY KEY,
    IssuedCount int NOT NULL CHECK (IssuedCount >= 0)
);