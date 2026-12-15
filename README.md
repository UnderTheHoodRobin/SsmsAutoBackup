# SsmsAutoBackup

An open-source extension for SQL Server Management Studio (SSMS) that automatically creates backup tables before manually executing UPDATE and DELETE statements using its Safe Execute command.

**One installer. No application code changes. Backup before manual modifications.**

## Why I Built This

As a developer working with SQL Server, I frequently execute UPDATE and DELETE queries manually through SSMS.

Sometimes, a small mistake in a WHERE condition or JOIN can result in unintended data modifications or data loss.

SQL Server already provides several mechanisms for maintaining data history and recovering data, such as:

- System-versioned temporal tables
- Database triggers
- Change Data Capture (CDC)
- Custom audit and history tables
- Database backups

However, these approaches may require database-level configuration, schema changes, additional storage and ongoing performance overhead.

They generally operate regardless of whether a modification originates from a C# application, an API, a background service or a developer manually executing SQL.

My requirement was different.

**What if I only wanted to back up records before manually modifying them through SSMS, without affecting normal application operations?**

That is why I created SsmsAutoBackup.

## How It Works

When a developer executes an UPDATE or DELETE statement using the extension's Safe Execute command, the extension:

1. Parses the SQL statement.
2. Identifies the target table and supported filtering conditions.
3. Generates a uniquely named backup table.
4. Copies the matching records into the backup table.
5. Executes the original SQL statement.

Each supported modification receives its own backup table.

For example:

```sql
UPDATE Patients
SET Name = 'Updated Name'
WHERE ID = 10;
```

The extension generates SQL similar to:

```sql
SELECT *
INTO dbo.Patients_Backup_20261212_143000
FROM dbo.Patients
WHERE ID = 10;

UPDATE Patients
SET Name = 'Updated Name'
WHERE ID = 10;
```

The backup table retains the previous data for manual inspection or recovery.

## Key Advantages

- Designed specifically for manual SQL execution.
- No changes required to existing C#, Java, Python or other application code.
- No database triggers required.
- No temporal table configuration required.
- No permanent background monitoring.
- No additional backup processing for normal application-generated queries.
- Creates separate backup tables for supported modifications.
- Supports WHERE conditions, table aliases and supported JOIN queries.
- Easy installation and uninstallation.
- Single EXE installer for supported SSMS versions.

## Compatibility

| SSMS Version | Status |
|---|---|
| SSMS 20 (32-bit) | Tested |
| SSMS 22 (64-bit) | Tested |
| Other versions | Planned / Not tested |

Both tested versions use the same extension binary and installer.

## Installation

1. Download the installer from GitHub Releases when available.
2. Close SSMS.
3. Run SsmsAutoBackup_Setup.exe.
4. Select your installed SSMS version.
5. Complete the installation.
6. Reopen SSMS.

Administrator privileges are required for installation.

## Usage

1. Open a SQL query window.
2. Write and select your UPDATE or DELETE query.
3. Navigate to **Tools → Invoke SafeExecuteCommand**.
4. The extension generates and executes the backup SQL followed by the original statement.

Regular F5 execution and application-generated SQL remain unaffected.

## Technologies Used

- C#
- .NET Framework 4.7.2
- Microsoft Visual Studio SDK
- Microsoft SQL ScriptDom
- Inno Setup

## Current Limitations

- Backups are generated only through the extension's Safe Execute command.
- Backup tables are regular database tables, not temporary tables.
- Backup creation and DML execution are not atomic.
- DML execution may continue if backup creation fails.
- Complex SQL statements may not be supported.
- Stored procedure execution is not currently supported.
- Backup tables consume additional database storage.
- Custom SSMS installation paths are not currently supported.

## Future Roadmap

This project is actively evolving, and I plan to improve it based on developer feedback.

- [ ] Prevent DML execution when backup creation fails.
- [ ] Custom keyboard shortcuts.
- [ ] Confirmation dialog before execution.
- [ ] Backup history management.
- [ ] Easy data restoration.
- [ ] Automatic cleanup of old backup tables.
- [ ] Configurable backup settings.
- [ ] Improved SQL statement support.
- [ ] Stored procedure execution support.
- [ ] Support for additional SSMS versions.
- [ ] Improved user interface.

## Contributing

Contributions, suggestions, feature requests and bug reports are welcome.

If you have experienced accidental data modifications while working with SQL Server, I would love to hear your feedback and ideas.

## Disclaimer

SsmsAutoBackup is currently an experimental developer tool. Use it on test databases only.

It is not a replacement for database backups, transaction management, auditing or disaster recovery mechanisms.

## Demo Video

https://github.com/user-attachments/assets/25229058-9884-4d13-8a04-253781ab22f9


## License

This project is licensed under the MIT License.
