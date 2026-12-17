-- LOCAL DEVELOPMENT ONLY.
-- 1) Register a normal customer through POST /accounts/customers.
-- 2) Replace the email below with that account's email.
-- 3) Run this script against the PayLink database after the Accounts migration.

DECLARE @AdminEmail nvarchar(256) = N'admin@example.test';
DECLARE @AdminUserId nvarchar(450);
DECLARE @AdminRoleId nvarchar(450);

SELECT @AdminUserId = [Id]
FROM [accounts].[AspNetUsers]
WHERE [NormalizedEmail] = UPPER(@AdminEmail);

IF @AdminUserId IS NULL
    THROW 50001, 'Admin user was not found. Register the user first and update @AdminEmail.', 1;

SELECT @AdminRoleId = [Id]
FROM [accounts].[AspNetRoles]
WHERE [NormalizedName] = N'ADMIN';

IF @AdminRoleId IS NULL
BEGIN
    SET @AdminRoleId = CONVERT(nvarchar(450), NEWID());

    INSERT INTO [accounts].[AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
    VALUES (@AdminRoleId, N'Admin', N'ADMIN', CONVERT(nvarchar(36), NEWID()));
END;

IF NOT EXISTS
(
    SELECT 1
    FROM [accounts].[AspNetUserRoles]
    WHERE [UserId] = @AdminUserId AND [RoleId] = @AdminRoleId
)
BEGIN
    INSERT INTO [accounts].[AspNetUserRoles] ([UserId], [RoleId])
    VALUES (@AdminUserId, @AdminRoleId);
END;
