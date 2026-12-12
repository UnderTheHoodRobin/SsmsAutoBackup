using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System;
using System.ComponentModel.Design;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Task = System.Threading.Tasks.Task;

namespace SsmsAutoBackup
{
	/// <summary>
	/// Command handler
	/// </summary>
	internal sealed class SafeExecuteCommand
	{
		/// <summary>
		/// Command ID.
		/// </summary>
		public const int CommandId = 0x0100;

		/// <summary>
		/// Command menu group (command set GUID).
		/// </summary>
		public static readonly Guid CommandSet = new Guid("54f99688-5372-4756-9d7f-633a005fb91f");

		/// <summary>
		/// VS Package that provides this command, not null.
		/// </summary>
		private readonly AsyncPackage package;

		/// <summary>
		/// Initializes a new instance of the <see cref="SafeExecuteCommand"/> class.
		/// Adds our command handlers for menu (commands must exist in the command table file)
		/// </summary>
		/// <param name="package">Owner package, not null.</param>
		/// <param name="commandService">Command service to add command to, not null.</param>
		private SafeExecuteCommand(AsyncPackage package, OleMenuCommandService commandService)
		{
			this.package = package ?? throw new ArgumentNullException(nameof(package));
			commandService = commandService ?? throw new ArgumentNullException(nameof(commandService));

			var menuCommandID = new CommandID(CommandSet, CommandId);
			var menuItem = new MenuCommand(this.Execute, menuCommandID);
			commandService.AddCommand(menuItem);
		}

		/// <summary>
		/// Gets the instance of the command.
		/// </summary>
		public static SafeExecuteCommand Instance
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets the service provider from the owner package.
		/// </summary>
		private Microsoft.VisualStudio.Shell.IAsyncServiceProvider ServiceProvider
		{
			get
			{
				return this.package;
			}
		}

		/// <summary>
		/// Initializes the singleton instance of the command.
		/// </summary>
		/// <param name="package">Owner package, not null.</param>
		public static async Task InitializeAsync(AsyncPackage package)
		{
			// Switch to the main thread - the call to AddCommand in SafeExecuteCommand's constructor requires
			// the UI thread.
			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);

			OleMenuCommandService commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
			Instance = new SafeExecuteCommand(package, commandService);
		}

		/// <summary>
		/// This function is the callback used to execute the command when the menu item is clicked.
		/// See the constructor to see how the menu item is associated with this function using
		/// OleMenuCommandService service and MenuCommand class.
		/// </summary>
		/// <param name="sender">Event sender.</param>
		/// <param name="e">Event args.</param>
		//private void Execute(object sender, EventArgs e)
		//{
		//	ThreadHelper.ThrowIfNotOnUIThread();
		//	string message = string.Format(CultureInfo.CurrentCulture, "Inside {0}.MenuItemCallback()", this.GetType().FullName);
		//	string title = "SafeExecuteCommand";

		//	// Show a message box to prove we were here
		//	VsShellUtilities.ShowMessageBox(
		//		this.package,
		//		message,
		//		title,
		//		OLEMSGICON.OLEMSGICON_INFO,
		//		OLEMSGBUTTON.OLEMSGBUTTON_OK,
		//		OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
		//}

		private void Execute(object sender, EventArgs e)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
			if (dte?.ActiveDocument == null) return;

			var selection = dte.ActiveDocument.Selection as EnvDTE.TextSelection;
			if (selection == null || string.IsNullOrWhiteSpace(selection.Text))
			{
				VsShellUtilities.ShowMessageBox(
					this.package,
					"Please highlight the DML query you want to back up and execute.",
					"SSMS Auto-Backup",
					OLEMSGICON.OLEMSGICON_INFO,
					OLEMSGBUTTON.OLEMSGBUTTON_OK,
					OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
				return;
			}

			string originalSql = selection.Text;
			string wrappedSql = SqlBackupHelper.WrapWithBackupIfDml(originalSql);

			// Replace the highlighted text with the backup + DML script and keep it highlighted
			if (wrappedSql != originalSql)
			{
				selection.Insert(wrappedSql, (int)EnvDTE.vsInsertFlags.vsInsertFlagsContainNewText);
			}

			// Trigger SSMS's native Execute button on the highlighted text
			dte.ExecuteCommand("Query.Execute");
		}

	}
}
