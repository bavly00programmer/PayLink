# ADR-003: SQL Server and Module-Owned Persistence

Status: Accepted

Use SQL Server 2022 with EF Core 10. One initial database is divided into module-owned schemas and DbContexts. Each module owns its migrations and persistence configuration. No cross-module context/repository access or EF entity navigation is allowed. A shared physical database does not imply shared ownership. Connection strings and SA credentials are passed through environment variables/user secrets.
