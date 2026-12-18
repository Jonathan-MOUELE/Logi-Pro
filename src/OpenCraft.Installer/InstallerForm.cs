using System.Diagnostics;

namespace OpenCraft.Installer;

internal sealed class InstallerForm : Form
{
    private readonly TextBox _txtInstallDir;
    private readonly TextBox _txtDraftsDir;
    private readonly CheckBox _chkShortcuts;
    private readonly CheckBox _chkLaunchAfter;
    private readonly ProgressBar _progressBar;
    private readonly Label _lblStatus;
    private readonly Button _btnInstall;

    public InstallerForm(string defaultInstallDir, string defaultDraftsDir)
    {
        Text = $"{Program.AppDisplayName} {Program.AppVersion} — Installation";
        Width = 620;
        Height = 420;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(14, 15, 18);
        ForeColor = Color.FromArgb(243, 244, 246);
        Font = new Font("Segoe UI", 9.5f);

        var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Color.FromArgb(20, 22, 28) };
        header.Controls.Add(new Label
        {
            Text = Program.AppDisplayName,
            Font = new Font("Segoe UI", 16f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 198, 215),
            Location = new Point(22, 14),
            AutoSize = true
        });
        header.Controls.Add(new Label
        {
            Text = "Suite open source de montage vidéo, retouche photo, colorimétrie & sync matériel pro",
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(156, 163, 175),
            Location = new Point(22, 46),
            AutoSize = true
        });
        Controls.Add(header);

        Controls.Add(new Label { Text = "Dossier d'installation du logiciel :", Location = new Point(22, 98), AutoSize = true });
        _txtInstallDir = new TextBox
        {
            Text = defaultInstallDir,
            Location = new Point(22, 120),
            Width = 465,
            BackColor = Color.FromArgb(26, 28, 36),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(_txtInstallDir);

        var btnBrowseInstall = new Button
        {
            Text = "Parcourir...",
            Location = new Point(495, 118),
            Width = 90,
            Height = 27,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(36, 39, 49),
            ForeColor = Color.White
        };
        btnBrowseInstall.Click += (_, _) => BrowseFolder(_txtInstallDir, "Choisir le dossier d'installation");
        Controls.Add(btnBrowseInstall);

        Controls.Add(new Label { Text = "Dossier de base des projets (Drafts, médias, autosave) :", Location = new Point(22, 162), AutoSize = true });
        _txtDraftsDir = new TextBox
        {
            Text = defaultDraftsDir,
            Location = new Point(22, 184),
            Width = 465,
            BackColor = Color.FromArgb(26, 28, 36),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(_txtDraftsDir);

        var btnBrowseDrafts = new Button
        {
            Text = "Parcourir...",
            Location = new Point(495, 182),
            Width = 90,
            Height = 27,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(36, 39, 49),
            ForeColor = Color.White
        };
        btnBrowseDrafts.Click += (_, _) => BrowseFolder(_txtDraftsDir, "Choisir le dossier de base pour vos projets");
        Controls.Add(btnBrowseDrafts);

        _chkShortcuts = new CheckBox
        {
            Text = "Créer les raccourcis Bureau et Menu Démarrer + enregistrer dans Applications Windows",
            Checked = true,
            Location = new Point(22, 228),
            AutoSize = true
        };
        Controls.Add(_chkShortcuts);

        _chkLaunchAfter = new CheckBox
        {
            Text = "Lancer OpenCraft Studio après l'installation",
            Checked = true,
            Location = new Point(22, 254),
            AutoSize = true
        };
        Controls.Add(_chkLaunchAfter);

        _progressBar = new ProgressBar
        {
            Location = new Point(22, 294),
            Width = 563,
            Height = 14,
            Style = ProgressBarStyle.Marquee,
            Visible = false
        };
        Controls.Add(_progressBar);

        _lblStatus = new Label
        {
            Text = "Prêt à installer (désinstallable via Paramètres Windows > Applications).",
            Location = new Point(22, 314),
            Width = 563,
            ForeColor = Color.FromArgb(156, 163, 175)
        };
        Controls.Add(_lblStatus);

        _btnInstall = new Button
        {
            Text = "Installer OpenCraft Studio",
            Location = new Point(395, 336),
            Width = 190,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0, 198, 215),
            ForeColor = Color.FromArgb(9, 11, 14),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold)
        };
        _btnInstall.Click += OnInstallClickAsync;
        Controls.Add(_btnInstall);
    }

    private static void BrowseFolder(TextBox target, string title)
    {
        using var dlg = new FolderBrowserDialog { Description = title, SelectedPath = target.Text };
        if (dlg.ShowDialog() == DialogResult.OK)
            target.Text = dlg.SelectedPath;
    }

    private async void OnInstallClickAsync(object? sender, EventArgs e)
    {
        _btnInstall.Enabled = false;
        _progressBar.Visible = true;
        string installDir = _txtInstallDir.Text.Trim();
        string draftsDir = _txtDraftsDir.Text.Trim();
        bool shortcuts = _chkShortcuts.Checked;

        var progress = new Progress<string>(msg => _lblStatus.Text = msg);
        try
        {
            await Task.Run(() => Program.PerformInstall(installDir, draftsDir, shortcuts, progress));
            _progressBar.Visible = false;
            _lblStatus.Text = "Installation réussie !";

            if (_chkLaunchAfter.Checked)
            {
                string exe = Path.Combine(installDir, "OpenCraftStudio.exe");
                if (File.Exists(exe))
                    Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = installDir, UseShellExecute = true });
            }
            Close();
        }
        catch (Exception ex)
        {
            _progressBar.Visible = false;
            _btnInstall.Enabled = true;
            _lblStatus.Text = $"Erreur : {ex.Message}";
            MessageBox.Show($"Erreur d'installation : {ex.Message}", Program.AppDisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
