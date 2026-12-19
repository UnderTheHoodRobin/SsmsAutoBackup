
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SsmsAutoBackup
{
	public static class SqlBackupHelper
	{
		public static string WrapWithBackupIfDml(string selectedSql)
		{
			if (string.IsNullOrWhiteSpace(selectedSql))
				return selectedSql;

			var parser = new TSql160Parser(
				initialQuotedIdentifiers: true);

			var generator = new Sql160ScriptGenerator();

			TSqlFragment fragment;
			IList<ParseError> errors;

			using (var reader = new StringReader(selectedSql))
			{
				fragment = parser.Parse(reader, out errors);
			}

			if (errors != null && errors.Count > 0)
			{
				throw new InvalidOperationException(
					"SQL parsing failed. Execution cancelled.");
			}

			if (!(fragment is TSqlScript script))
				return selectedSql;

			if (script.Batches.Count == 0)
				return selectedSql;

			if (script.Batches.Count != 1)
			{
				throw new NotSupportedException(
					"GO-separated batches are not supported yet.");
			}

			var sb = new StringBuilder();

			string timestamp = DateTime.Now
				.ToString("yyyyMMdd_HHmmss_fff");

			string executionId = Guid.NewGuid()
				.ToString("N").Substring(0, 8);

			int counter = 0;
			int lastPosition = 0;

			foreach (var statement in script.Batches[0].Statements)
			{
				DataModificationSpecification? spec = null;

				FromClause? fromClause = null;
				WhereClause? whereClause = null;

				// Detect UPDATE.
				if (statement is UpdateStatement update)
				{
					if (update.WithCtesAndXmlNamespaces != null)
					{
						throw new NotSupportedException(
							"UPDATE with CTE is not supported yet.");
					}

					spec = update.UpdateSpecification;

					fromClause =
						update.UpdateSpecification.FromClause;

					whereClause =
						update.UpdateSpecification.WhereClause;
				}

				// Detect DELETE.
				else if (statement is DeleteStatement delete)
				{
					if (delete.WithCtesAndXmlNamespaces != null)
					{
						throw new NotSupportedException(
							"DELETE with CTE is not supported yet.");
					}

					spec = delete.DeleteSpecification;

					fromClause =
						delete.DeleteSpecification.FromClause;

					whereClause =
						delete.DeleteSpecification.WhereClause;
				}

				// INSERT has no previous records to back up.
				// Execute ordinary INSERT and SELECT unchanged.
				else if (statement is InsertStatement ||
						 statement is SelectStatement)
				{
					var visitor = new DmlVisitor();
					statement.Accept(visitor);

					int expectedCount =
						statement is InsertStatement ? 1 : 0;

					if (visitor.Count != expectedCount)
					{
						throw new NotSupportedException(
							"Nested DML is not supported yet.");
					}

					continue;
				}

				// Reject unsupported statements.
				else
				{
					throw new NotSupportedException(
						"Only SELECT, INSERT, UPDATE and DELETE " +
						"statements are supported.");
				}

				var dmlVisitor = new DmlVisitor();
				statement.Accept(dmlVisitor);

				if (dmlVisitor.Count != 1)
				{
					throw new NotSupportedException(
						"Nested DML is not supported yet.");
				}

				counter++;

				// Resolve actual table name from target or alias.
				NamedTableReference targetTable =
					ResolveTargetTable(spec.Target, fromClause);

				string fullName = GetFullTableName(targetTable);

				string tableName = targetTable.SchemaObject
					.BaseIdentifier.Value;

				string cleanName = tableName;

				if (cleanName.Length > 70)
					cleanName = cleanName.Substring(0, 70);

				string backupName =
					cleanName +
					"_Backup_" +
					timestamp + "_" +
					executionId + "_" +
					counter.ToString("D3");

				string backupTable =
					"[dbo]." + QuoteIdentifier(backupName);

				// Preserve original SQL preceding this statement.
				sb.Append(selectedSql.Substring(
					lastPosition,
					statement.StartOffset - lastPosition));

				sb.AppendLine();
				sb.AppendLine(
					"-- [Auto-Backup Generated Before DML]");

				// Normal UPDATE or DELETE without JOIN.
				if (fromClause == null)
				{
					sb.AppendLine(
						$"SELECT * INTO {backupTable}");

					sb.AppendLine($"FROM {fullName}");
				}

				// UPDATE or DELETE with JOIN.
				else
				{
					string qualifier;

					if (targetTable.Alias != null)
					{
						qualifier = QuoteIdentifier(
							targetTable.Alias.Value);
					}
					else
					{
						qualifier = fullName;
					}

					// Select columns only from the target table.
					sb.AppendLine(
						$"SELECT {qualifier}.* INTO {backupTable}");

					generator.GenerateScript(
						fromClause,
						out string fromSql);

					sb.AppendLine(fromSql);
				}

				// Preserve original WHERE condition.
				if (whereClause != null)
				{
					generator.GenerateScript(
						whereClause,
						out string whereSql);

					sb.AppendLine(whereSql);
				}

				sb.AppendLine(";");
				sb.AppendLine();

				// Mark the backup table as created by our extension.
				sb.AppendLine("-- [Auto-Backup Metadata]");

				sb.AppendLine("IF @@ERROR = 0");
				sb.AppendLine("BEGIN");

				sb.AppendLine("    EXEC sys.sp_addextendedproperty");
				sb.AppendLine("        @name = N'SsmsAutoBackup.CreatedBy',");
				sb.AppendLine("        @value = N'SsmsAutoBackup',");
				sb.AppendLine("        @level0type = N'SCHEMA',");
				sb.AppendLine("        @level0name = N'dbo',");
				sb.AppendLine("        @level1type = N'TABLE',");
				sb.AppendLine(
					$"        @level1name = N'{backupName.Replace("'", "''")}';");

				sb.AppendLine("END;");
				sb.AppendLine();

				sb.AppendLine("-- [Original SQL]");

				// Append original statement without modifying it.
				sb.AppendLine(selectedSql.Substring(
					statement.StartOffset,
					statement.FragmentLength));

				// Ensure the statement is terminated.
				sb.AppendLine(";");
				sb.AppendLine();

				lastPosition =
					statement.StartOffset +
					statement.FragmentLength;
			}

			// No UPDATE or DELETE found.
			if (counter == 0)
				return selectedSql;

			// Preserve any remaining original SQL.
			if (lastPosition < selectedSql.Length)
			{
				sb.Append(selectedSql.Substring(lastPosition));
			}

			return sb.ToString();
		}

		private static NamedTableReference ResolveTargetTable(
			TableReference target,
			FromClause? fromClause)
		{
			if (!(target is NamedTableReference namedTarget))
			{
				throw new NotSupportedException(
					"Unsupported target table.");
			}

			ValidateTable(namedTarget);

			// No JOIN: target is already the real table.
			if (fromClause == null)
				return namedTarget;

			string targetName = namedTarget.SchemaObject
				.BaseIdentifier.Value;

			var sourceTables =
				new List<NamedTableReference>();

			foreach (var reference in fromClause.TableReferences)
			{
				CollectSourceTables(reference, sourceTables);
			}

			// Resolve alias, e.g. UPDATE p FROM Patients p.
			if (namedTarget.SchemaObject.Identifiers.Count == 1)
			{
				NamedTableReference? aliasMatch = null;

				foreach (var source in sourceTables)
				{
					if (source.Alias != null &&
						string.Equals(
							source.Alias.Value,
							targetName,
							StringComparison.Ordinal))
					{
						if (aliasMatch != null)
						{
							throw new NotSupportedException(
								"Ambiguous table alias.");
						}

						aliasMatch = source;
					}
				}

				if (aliasMatch != null)
				{
					ValidateTable(aliasMatch);
					return aliasMatch;
				}
			}

			// Resolve direct table name.
			NamedTableReference? tableMatch = null;

			foreach (var source in sourceTables)
			{
				if (source.Alias == null &&
					SameTableName(namedTarget, source))
				{
					if (tableMatch != null)
					{
						throw new NotSupportedException(
							"Ambiguous target table.");
					}

					tableMatch = source;
				}
			}

			if (tableMatch != null)
			{
				ValidateTable(tableMatch);
				return tableMatch;
			}

			throw new NotSupportedException(
				"Could not resolve the actual target table. " +
				"Please use an explicit table alias.");
		}

		private static void CollectSourceTables(
			TableReference reference,
			List<NamedTableReference> tables)
		{
			// Normal table.
			if (reference is NamedTableReference named)
			{
				tables.Add(named);
				return;
			}

			// INNER, LEFT, RIGHT and FULL JOIN.
			if (reference is QualifiedJoin qualifiedJoin)
			{
				CollectSourceTables(
					qualifiedJoin.FirstTableReference,
					tables);

				CollectSourceTables(
					qualifiedJoin.SecondTableReference,
					tables);

				return;
			}

			// CROSS JOIN and similar joins.
			if (reference is UnqualifiedJoin unqualifiedJoin)
			{
				CollectSourceTables(
					unqualifiedJoin.FirstTableReference,
					tables);

				CollectSourceTables(
					unqualifiedJoin.SecondTableReference,
					tables);

				return;
			}

			throw new NotSupportedException(
				"Complex JOIN source is not supported yet.");
		}

		private static bool SameTableName(
			NamedTableReference first,
			NamedTableReference second)
		{
			var firstIds = first.SchemaObject.Identifiers;
			var secondIds = second.SchemaObject.Identifiers;

			if (firstIds.Count != secondIds.Count)
				return false;

			for (int i = 0; i < firstIds.Count; i++)
			{
				if (!string.Equals(
					firstIds[i].Value,
					secondIds[i].Value,
					StringComparison.Ordinal))
				{
					return false;
				}
			}

			return true;
		}

		private static void ValidateTable(
			NamedTableReference table)
		{
			if (table.SchemaObject.Identifiers.Count > 2)
			{
				throw new NotSupportedException(
					"Cross-database targets are not supported yet.");
			}

			string tableName =
				table.SchemaObject.BaseIdentifier.Value;

			if (tableName.StartsWith("#"))
			{
				throw new NotSupportedException(
					"Temporary tables are not supported yet.");
			}
		}

		private static string GetFullTableName(
			NamedTableReference table)
		{
			ValidateTable(table);

			string? schema = table.SchemaObject
				.SchemaIdentifier?.Value;

			string tableName = table.SchemaObject
				.BaseIdentifier.Value;

			return string.IsNullOrEmpty(schema)
				? QuoteIdentifier(tableName)
				: QuoteIdentifier(schema) + "." +
				  QuoteIdentifier(tableName);
		}

		private static string QuoteIdentifier(string name)
		{
			return "[" + name.Replace("]", "]]") + "]";
		}

		private class DmlVisitor : TSqlFragmentVisitor
		{
			public int Count { get; private set; }

			public override void Visit(UpdateSpecification node)
			{
				Count++;
				base.Visit(node);
			}

			public override void Visit(DeleteSpecification node)
			{
				Count++;
				base.Visit(node);
			}

			public override void Visit(InsertSpecification node)
			{
				Count++;
				base.Visit(node);
			}

			public override void Visit(MergeSpecification node)
			{
				Count++;
				base.Visit(node);
			}
		}
	}
}
