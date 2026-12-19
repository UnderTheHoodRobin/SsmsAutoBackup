using System;
using System.Drawing;
using System.Windows.Forms;

namespace SsmsAutoBackup
{
	internal sealed class CleanupBackupsForm : Form
	{
		private readonly ComboBox filterComboBox;

		public int SelectedDays { get; private set; }

		public CleanupBackupsForm()
		{
			Text = "SSMS Auto Backup - Cleanup";
			ClientSize = new Size(420, 210);
			StartPosition = FormStartPosition.CenterParent;
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false;
			MinimizeBox = false;
			ShowInTaskbar = false;

			var label = new Label
			{
				Text = "Select backup retention filter:",
				Location = new Point(20, 20),
				AutoSize = true
			};

			filterComboBox = new ComboBox
			{
				Location = new Point(20, 50),
				Width = 380,
				DropDownStyle = ComboBoxStyle.DropDownList
			};

			filterComboBox.Items.AddRange(new object[]
			{
				"All backups",
				"Older than 3 days",
				"Older than 7 days",
				"Older than 15 days",
				"Older than 30 days",
				"Older than 60 days",
				"Older than 90 days"
			});

			filterComboBox.SelectedIndex = 0;

			var infoLabel = new Label
			{
				Text = "No tables will be deleted automatically.\n" +
					   "A cleanup SQL script will be generated.",
				Location = new Point(20, 95),
				Size = new Size(380, 45)
			};

			var generateButton = new Button
			{
				Text = "Generate Cleanup Script",
				Location = new Point(125, 160),
				Size = new Size(185, 30)
			};

			generateButton.Click += (sender, e) =>
			{
				int[] days = { 0, 3, 7, 15, 30, 60, 90 };

				SelectedDays =
					days[filterComboBox.SelectedIndex];

				DialogResult = DialogResult.OK;
				Close();
			};

			var cancelButton = new Button
			{
				Text = "Cancel",
				Location = new Point(320, 160),
				Size = new Size(80, 30),
				DialogResult = DialogResult.Cancel
			};

			Controls.Add(label);
			Controls.Add(filterComboBox);
			Controls.Add(infoLabel);
			Controls.Add(generateButton);
			Controls.Add(cancelButton);

			AcceptButton = generateButton;
			CancelButton = cancelButton;
		}
	}
}