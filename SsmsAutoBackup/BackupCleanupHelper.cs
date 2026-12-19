using System;
using System.Data;
using System.Text;

namespace SsmsAutoBackup
{
	internal static class BackupCleanupHelper
	{
		public static string GenerateCleanupScript(
			IDbConnection connection,
			int selectedDays)
		{
			if (selectedDays < 0)
				throw new ArgumentOutOfRangeException(
					nameof(selectedDays));

			var sb = new StringBuilder();

			sb.AppendLine("-- SSMS Auto Backup - Cleanup");
			sb.AppendLine("-- Review before executing.");
			sb.AppendLine("-- No tables are deleted automatically.");
			sb.AppendLine();

			using (var command = connection.CreateCommand())
			{
				command.CommandTimeout = 30;

				command.CommandText = @"
SELECT
    s.name AS SchemaName,
    t.name AS TableName,
    t.create_date AS CreatedOn
FROM sys.tables t
INNER JOIN sys.schemas s
    ON s.schema_id = t.schema_id
INNER JOIN sys.extended_properties ep
    ON ep.major_id = t.object_id
    AND ep.minor_id = 0
    AND ep.class = 1
WHERE ep.name = N'SsmsAutoBackup.CreatedBy'
    AND CONVERT(NVARCHAR(128), ep.value)
        = N'SsmsAutoBackup'
    AND (
        @Days = 0
        OR t.create_date < DATEADD(DAY, -@Days, GETDATE())
    )
ORDER BY t.create_date ASC;";

				var parameter = command.CreateParameter();
				parameter.ParameterName = "@Days";
				parameter.DbType = DbType.Int32;
				parameter.Value = selectedDays;

				command.Parameters.Add(parameter);

				int count = 0;

				using (var reader = command.ExecuteReader())
				{
					while (reader.Read())
					{
						string schema = reader.GetString(0);
						string table = reader.GetString(1);
						DateTime createdOn = reader.GetDateTime(2);

						count++;

						sb.AppendLine(
							$"-- Backup #{count}");

						sb.AppendLine(
							$"-- Created: {createdOn:yyyy-MM-dd HH:mm:ss}");

						sb.AppendLine(
	$"DROP TABLE {QuoteIdentifier(schema)}." +
	$"{QuoteIdentifier(table)};");

						sb.AppendLine();
					}
				}

				sb.Insert(0,
					$"-- Total backups found: {count}" +
					Environment.NewLine);

				if (count == 0)
					sb.AppendLine("-- No matching backups found.");
			}

			return sb.ToString();
		}

		private static string QuoteIdentifier(string name)
		{
			return "[" + name.Replace("]", "]]") + "]";
		}
	}
}