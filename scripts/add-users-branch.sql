/* Add Branch / TerminalName and widen RoleName on Users (safe to run multiple times). */
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.Users', N'Branch') IS NULL
BEGIN
    ALTER TABLE dbo.Users
        ADD [Branch] NVARCHAR(150) NULL;
END
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.Users', N'TerminalName') IS NULL
BEGIN
    ALTER TABLE dbo.Users
        ADD [TerminalName] NVARCHAR(100) NULL;
END
GO

/* "Administrator" needs more than a short legacy RoleName column. */
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.Users', N'RoleName') IS NOT NULL
   AND COL_LENGTH(N'dbo.Users', N'RoleName') < 50
BEGIN
    ALTER TABLE dbo.Users ALTER COLUMN [RoleName] NVARCHAR(50) NOT NULL;
END
GO
