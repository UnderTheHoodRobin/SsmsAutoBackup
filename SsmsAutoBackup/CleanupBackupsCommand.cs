using Microsoft.VisualStudio.Shell;
using System;
using System.ComponentModel.Design;
using System.Windows.Forms;
using Task = System.Threading.Tasks.Task;

namespace SsmsAutoBackup
{
	internal sealed class CleanupBackupsCommand
	{
		public const int CommandId = 0x0101;

		public static readonly Guid CommandSet =
			SafeExecuteCommand.CommandSet;

		private CleanupBackupsCommand(
			OleMenuCommandService commandService)
		{
			var commandId =
				new CommandID(CommandSet, CommandId);

			var menuItem =
				new MenuCommand(Execute, commandId);

			commandService.AddCommand(menuItem);
		}

		public static async Task InitializeAsync(
			AsyncPackage package)
		{
			await ThreadHelper.JoinableTaskFactory
				.SwitchToMainThreadAsync(package.DisposalToken);

			var commandService =
				await package.GetServiceAsync(
					typeof(IMenuCommandService))
				as OleMenuCommandService;

			if (commandService == null)
				return;

			new CleanupBackupsCommand(commandService);
		}

		//private void Execute(object sender, EventArgs e)
		//{
		//	ThreadHelper.ThrowIfNotOnUIThread();

		//	try
		//	{
		//		SsmsConnectionHelper.OpenNewQuery(
		//			"-- SSMS Auto Backup Cleanup\n\n" +
		//			"SELECT DB_NAME();\n" +
		//			"SELECT @@SERVERNAME;");
		//	}
		//	catch (Exception ex)
		//	{
		//		MessageBox.Show(
		//			ex.ToString(),
		//			"Cleanup Error",
		//			MessageBoxButtons.OK,
		//			MessageBoxIcon.Error);
		//	}
		//}

		private void Execute(object sender, EventArgs e)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			try
			{
				using (var form = new CleanupBackupsForm())
				{
					if (form.ShowDialog() != DialogResult.OK)
						return;

					var connectionInfo =
						SsmsConnectionHelper.GetActiveConnectionInfo();

					string cleanupSql;

					using (var connection =
						SsmsConnectionHelper.CreateDatabaseConnection(
							connectionInfo))
					{
						cleanupSql =
							BackupCleanupHelper.GenerateCleanupScript(
								connection,
								form.SelectedDays);
					}

					SsmsConnectionHelper.OpenNewQuery(cleanupSql);
				}
			}
			catch (Exception ex)
			{
				MessageBox.Show(
					ex.ToString(),
					"Cleanup Error",
					MessageBoxButtons.OK,
					MessageBoxIcon.Error);
			}
		}
	}
}