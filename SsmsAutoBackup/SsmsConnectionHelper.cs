using System;
using System.Reflection;
using Microsoft.VisualStudio.Shell;
using System.Linq;
using System.Data;
using System.IO;

namespace SsmsAutoBackup
{
	internal static class SsmsConnectionHelper
	{
		public static object GetActiveConnectionInfo()
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			var serviceCacheType = AppDomain.CurrentDomain
	.GetAssemblies()
	.Select(a => a.GetType(
		"Microsoft.SqlServer.Management.UI.VSIntegration.ServiceCache",
		throwOnError: false))
	.FirstOrDefault(t => t != null);

			if (serviceCacheType == null)
			{
				throw new InvalidOperationException(
					"ServiceCache was not found in loaded SSMS assemblies.");
			}

			var assembly = serviceCacheType.Assembly;

			//System.Windows.Forms.MessageBox.Show(
			//	assembly.FullName,
			//	"Detected SSMS Assembly");

			var scriptFactoryProperty =
				serviceCacheType.GetProperty(
					"ScriptFactory",
					BindingFlags.Public | BindingFlags.Static);

			var scriptFactory =
				scriptFactoryProperty?.GetValue(null);

			if (scriptFactory == null)
				throw new InvalidOperationException(
					"SSMS ScriptFactory is unavailable.");

			var interfaceType = scriptFactory.GetType()
		.GetInterfaces()
		.FirstOrDefault(t =>
			t.Name == "IScriptFactory");

			if (interfaceType == null)
			{
				throw new InvalidOperationException(
					"IScriptFactory interface was not found.");
			}

			var activeConnection = interfaceType
				.GetProperty("CurrentlyActiveWndConnectionInfo")
				?.GetValue(scriptFactory);

			if (activeConnection == null)
				throw new InvalidOperationException(
					"No active query connection found.");

			var connectionType = activeConnection.GetType();

			if (connectionType.GetProperty("Live")
				?.GetValue(activeConnection) is not true)
			{
				throw new InvalidOperationException(
					"The active query is not connected.");
			}

			if (connectionType.GetProperty("IsMultipleConnection")
				?.GetValue(activeConnection) is true)
			{
				throw new NotSupportedException(
					"Multiple server connections are not supported.");
			}

			var uiConnectionInfo = connectionType
				.GetProperty("UIConnectionInfo")
				?.GetValue(activeConnection);

			return uiConnectionInfo
				?? throw new InvalidOperationException(
					"Connection information is unavailable.");
		}

		public static string GetDatabaseName(object connectionInfo)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			var utilType = AppDomain.CurrentDomain
				.GetAssemblies()
				.Select(a => a.GetType(
					"Microsoft.SqlServer.Management.UI.ConnectionDlg.UIConnectionInfoUtil",
					throwOnError: false))
				.FirstOrDefault(t => t != null);

			if (utilType == null)
			{
				var assembly = Assembly.Load("ConnectionDlg");

				utilType = assembly.GetType(
					"Microsoft.SqlServer.Management.UI.ConnectionDlg.UIConnectionInfoUtil",
					throwOnError: true);
			}

			var method = utilType.GetMethods(
					BindingFlags.Public | BindingFlags.Static)
				.FirstOrDefault(m =>
					m.Name == "GetDatabaseName" &&
					m.GetParameters().Length == 1 &&
					m.GetParameters()[0].ParameterType
						.IsInstanceOfType(connectionInfo));

			if (method == null)
				throw new InvalidOperationException(
					"GetDatabaseName method was not found.");

			var databaseName =
				method.Invoke(null, new[] { connectionInfo }) as string;

			if (string.IsNullOrWhiteSpace(databaseName))
				throw new InvalidOperationException(
					"Could not determine the database name.");

			return databaseName;
		}

		public static IDbConnection CreateDatabaseConnection(
	object connectionInfo)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			var databaseName = GetDatabaseName(connectionInfo);

			var utilType = AppDomain.CurrentDomain
				.GetAssemblies()
				.Select(a => a.GetType(
					"Microsoft.SqlServer.Management.UI.ConnectionDlg.UIConnectionInfoUtil",
					throwOnError: false))
				.FirstOrDefault(t => t != null);

			if (utilType == null)
			{
				utilType = Assembly.Load("ConnectionDlg")
					.GetType(
						"Microsoft.SqlServer.Management.UI.ConnectionDlg.UIConnectionInfoUtil",
						throwOnError: true);
			}

			var method = utilType.GetMethods(
				BindingFlags.Public | BindingFlags.Static)
				.FirstOrDefault(m =>
					m.Name == "GetCoreConnectionInfo" &&
					m.GetParameters().Length == 1 &&
					m.GetParameters()[0].ParameterType
						.IsInstanceOfType(connectionInfo));

			if (method == null)
				throw new InvalidOperationException(
					"GetCoreConnectionInfo method was not found.");

			var coreInfo = method.Invoke(
				null, new[] { connectionInfo });

			if (coreInfo == null)
				throw new InvalidOperationException(
					"Core connection information is unavailable.");

			var createMethod = coreInfo.GetType()
				.GetMethod("CreateConnectionObject", Type.EmptyTypes);

			var connection = createMethod?.Invoke(coreInfo, null)
				as IDbConnection;

			if (connection == null)
				throw new InvalidOperationException(
					"Could not create SQL connection.");

			try
			{
				connection.Open();

				if (!string.Equals(
					connection.Database,
					databaseName,
					StringComparison.Ordinal))
				{
					connection.ChangeDatabase(databaseName);
				}

				return connection;
			}
			catch
			{
				connection.Dispose();
				throw;
			}
		}

		public static void OpenNewQuery(string sql)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			var connectionInfo = GetActiveConnectionInfo();

			var serviceCacheType = AppDomain.CurrentDomain
				.GetAssemblies()
				.Select(a => a.GetType(
					"Microsoft.SqlServer.Management.UI.VSIntegration.ServiceCache",
					throwOnError: false))
				.FirstOrDefault(t => t != null);

			var scriptFactory = serviceCacheType?
				.GetProperty(
					"ScriptFactory",
					BindingFlags.Public | BindingFlags.Static)
				?.GetValue(null);

			if (scriptFactory == null)
				throw new InvalidOperationException(
					"ScriptFactory is unavailable.");

			var interfaceType = scriptFactory.GetType()
				.GetInterfaces()
				.FirstOrDefault(t => t.Name == "IScriptFactory");

			if (interfaceType == null)
				throw new InvalidOperationException(
					"IScriptFactory was not found.");

			var method = interfaceType.GetMethods()
				.FirstOrDefault(m =>
				{
					var p = m.GetParameters();

					return m.Name == "CreateNewScript" &&
						   p.Length == 3 &&
						   p[0].ParameterType == typeof(string) &&
						   p[1].ParameterType.IsInstanceOfType(connectionInfo) &&
						   p[2].ParameterType == typeof(System.Data.IDbConnection);
				});

			if (method == null)
				throw new InvalidOperationException(
					"CreateNewScript method was not found.");
			string tempFile = Path.Combine(
				Path.GetTempPath(),
				$"SsmsAutoBackup_{Guid.NewGuid():N}.sql");

			File.WriteAllText(
				tempFile,
				sql,
				System.Text.Encoding.UTF8);

			method.Invoke(scriptFactory, new object?[]
			{
				tempFile,
				connectionInfo,
				null
						});
		}
	}
}