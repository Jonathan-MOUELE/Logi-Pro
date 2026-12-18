using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace OpenCraft.Installer;

internal sealed class InstallerForm : Form
{
    private readonly TextBox _txtInstallDir;
    private readonly TextBox _txtDraftsDir;
    private readonly CheckBox _chkShortcuts;
    private readonly CheckBox _chkLaunchAfter;
    private readonly Label _lblDiskInfo;
    private readonly Label _lblStatus;
    private readonly Label _lblPercent;
    private readonly Button _btnInstall;
    private readonly Button _btnCancel;
    private readonly StudioProgressBar _progressBar;
    private readonly Panel _leftRail;
    private readonly Image? _logo;

    private int _activeStep; // 0=Config, 1=Extract, 2=Workspace, 3=Done
    private bool _finished;
    private string _installedExePath = "";

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    public InstallerForm(string defaultInstallDir, string defaultDraftsDir)
    {
        _logo = Program.LoadEmbeddedLogo();

        Text = $"{Program.AppDisplayName} {Program.AppVersion}";
        Size = new Size(780, 500);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(10, 12, 18);
        ForeColor = Color.FromArgb(241, 245, 249);
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;

        // Subtle outer border paint
        Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(40, 48, 68), 1.5f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        };

        // Left Branded Gradient Sidebar (238px)
        _leftRail = new Panel { Dock = DockStyle.Left, Width = 238 };
        _leftRail.Paint += PaintLeftSidebar;
        _leftRail.MouseDown += OnDragWindowMouseDown;
        Controls.Add(_leftRail);

        // Top-right draggable title strip + Close / Minimize buttons
        var topStrip = new Panel { Location = new Point(238, 1), Size = new Size(541, 40), BackColor = Color.Transparent };
        topStrip.MouseDown += OnDragWindowMouseDown;
        Controls.Add(topStrip);

        var btnClose = MakeWindowChromeButton("✕", new Point(496, 6), Color.FromArgb(244, 63, 94));
        btnClose.Click += (_, _) => Close();
        topStrip.Controls.Add(btnClose);

        var btnMin = MakeWindowChromeButton("—", new Point(458, 6), Color.FromArgb(36, 42, 58));
        btnMin.Click += (_, _) => WindowState = FormWindowState.Minimized;
        topStrip.Controls.Add(btnMin);

        // Main Content Header
        var lblHeading = new Label
        {
            Text = "Installer OpenCraft Studio",
            Font = new Font("Segoe UI Semibold", 17f, FontStyle.Bold),
            ForeColor = Color.FromArgb(248, 250, 252),
            Location = new Point(268, 44),
            AutoSize = true
        };
        Controls.Add(lblHeading);

        var lblSub = new Label
        {
            Text = "Suite complète gratuite (MIT) — Montage 4K, Photo, Étalonnage DaVinci & Sync Pro.",
            UseMnemonic = false,
            Font = new Font("Segoe UI", 9.3f),
            ForeColor = Color.FromArgb(148, 163, 184),
            Location = new Point(270, 78),
            AutoSize = true
        };
        Controls.Add(lblSub);

        // Card 1: Install Directory
        var installCard = MakeInputCard("DOSSIER D'INSTALLATION DU LOGICIEL", defaultInstallDir, new Point(268, 114), out _txtInstallDir, "Choisir le dossier d'installation");
        Controls.Add(installCard);
        _txtInstallDir.TextChanged += (_, _) => UpdateDiskSpaceInfo();

        // Card 2: Base Drafts Folder
        var draftsCard = MakeInputCard("DOSSIER DE BASE DES PROJETS (DRAFTS, MÉDIAS, AUTOSAVE)", defaultDraftsDir, new Point(268, 196), out _txtDraftsDir, "Choisir le dossier de base pour vos projets");
        Controls.Add(draftsCard);

        // Disk space indicator
        _lblDiskInfo = new Label
        {
            Location = new Point(270, 276),
            Size = new Size(480, 20),
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = Color.FromArgb(52, 211, 153)
        };
        Controls.Add(_lblDiskInfo);
        UpdateDiskSpaceInfo();

        // Options Checkboxes
        _chkShortcuts = new CheckBox
        {
            Text = "Créer les raccourcis Bureau + Menu Démarrer et associer .ocproj",
            Checked = true,
            Location = new Point(270, 304),
            AutoSize = true,
            ForeColor = Color.FromArgb(226, 232, 240)
        };
        Controls.Add(_chkShortcuts);

        _chkLaunchAfter = new CheckBox
        {
            Text = "Lancer OpenCraft Studio dès la fin de l'installation",
            Checked = true,
            Location = new Point(270, 330),
            AutoSize = true,
            ForeColor = Color.FromArgb(226, 232, 240)
        };
        Controls.Add(_chkLaunchAfter);

        // Progress Bar + Live Status
        _progressBar = new StudioProgressBar
        {
            Location = new Point(270, 372),
            Size = new Size(480, 12)
        };
        Controls.Add(_progressBar);

        _lblStatus = new Label
        {
            Text = "Prêt — désinstallable proprement via Paramètres Windows > Applications.",
            Location = new Point(270, 392),
            Size = new Size(425, 22),
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(148, 163, 184)
        };
        Controls.Add(_lblStatus);

        _lblPercent = new Label
        {
            Text = "",
            Location = new Point(695, 392),
            Size = new Size(55, 22),
            TextAlign = ContentAlignment.TopRight,
            Font = new Font("Consolas", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(255, 72, 96)
        };
        Controls.Add(_lblPercent);

        // Bottom Action Bar
        var divider = new Panel { Location = new Point(239, 428), Size = new Size(540, 1), BackColor = Color.FromArgb(30, 36, 52) };
        Controls.Add(divider);

        _btnCancel = new Button
        {
            Text = "Annuler",
            Location = new Point(440, 444),
            Size = new Size(96, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(24, 28, 40),
            ForeColor = Color.FromArgb(203, 213, 225),
            Cursor = Cursors.Hand
        };
        _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(46, 54, 74);
        _btnCancel.Click += (_, _) => Close();
        Controls.Add(_btnCancel);

        _btnInstall = new Button
        {
            Text = "Installer maintenant",
            Location = new Point(548, 444),
            Size = new Size(202, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255, 45, 70),
            ForeColor = Color.FromArgb(255, 255, 255),
            Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _btnInstall.FlatAppearance.BorderSize = 0;
        _btnInstall.Click += OnPrimaryButtonClickAsync;
        Controls.Add(_btnInstall);
    }

    private void OnDragWindowMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, 0x2, 0);
    }

    private Button MakeWindowChromeButton(string text, Point loc, Color hoverColor)
    {
        var btn = new Button
        {
            Text = text,
            Location = loc,
            Size = new Size(34, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Color.FromArgb(156, 163, 175),
            Font = new Font("Segoe UI", 9.5f),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = hoverColor;
        btn.MouseEnter += (_, _) => btn.ForeColor = Color.White;
        btn.MouseLeave += (_, _) => btn.ForeColor = Color.FromArgb(156, 163, 175);
        return btn;
    }

    private Panel MakeInputCard(string caption, string initialPath, Point loc, out TextBox textBox, string browseTitle)
    {
        var card = new Panel
        {
            Location = loc,
            Size = new Size(482, 72),
            BackColor = Color.FromArgb(16, 19, 28)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(34, 41, 58), 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        card.Controls.Add(new Label
        {
            Text = caption,
            Location = new Point(12, 9),
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 7.8f, FontStyle.Bold),
            ForeColor = Color.FromArgb(126, 139, 163)
        });

        var tb = new TextBox
        {
            Text = initialPath,
            Location = new Point(12, 31),
            Width = 358,
            BackColor = Color.FromArgb(11, 13, 20),
            ForeColor = Color.FromArgb(241, 245, 249),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9.5f)
        };
        card.Controls.Add(tb);
        textBox = tb;

        var btn = new Button
        {
            Text = "Parcourir...",
            Location = new Point(378, 30),
            Size = new Size(92, 26),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(28, 33, 47),
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = new Font("Segoe UI", 8.8f),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(46, 54, 74);
        btn.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = browseTitle, SelectedPath = tb.Text };
            if (dlg.ShowDialog() == DialogResult.OK) tb.Text = dlg.SelectedPath;
        };
        card.Controls.Add(btn);
        return card;
    }

    private void UpdateDiskSpaceInfo()
    {
        try
        {
            string root = Path.GetPathRoot(_txtInstallDir.Text.Trim()) ?? "C:\\";
            var drive = new DriveInfo(root);
            double freeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
            _lblDiskInfo.Text = $"Espace requis : ~185 Mo   •   Libre sur {drive.Name.TrimEnd('\\')} — {freeGb:F1} Go";
            _lblDiskInfo.ForeColor = freeGb > 0.5 ? Color.FromArgb(52, 211, 153) : Color.FromArgb(244, 63, 94);
        }
        catch
        {
            _lblDiskInfo.Text = "Espace requis : ~185 Mo";
        }
    }

    private void PaintLeftSidebar(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var bg = new LinearGradientBrush(new Point(0, 0), new Point(238, Height),
            Color.FromArgb(17, 22, 36), Color.FromArgb(10, 12, 19)))
        {
            g.FillRectangle(bg, 0, 0, 238, Height);
        }

        using (var glow = new LinearGradientBrush(new Point(0, 0), new Point(238, 120),
            Color.FromArgb(46, 255, 45, 70), Color.FromArgb(0, 124, 58, 237)))
        {
            g.FillRectangle(glow, 0, 0, 238, 130);
        }

        using var borderPen = new Pen(Color.FromArgb(32, 39, 56), 1f);
        g.DrawLine(borderPen, 237, 0, 237, Height);

        if (_logo != null)
            g.DrawImage(_logo, 24, 28, 56, 56);

        using var titleFont = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8.5f);
        using var whiteBr = new SolidBrush(Color.FromArgb(248, 250, 252));
        using var cyanBr = new SolidBrush(Color.FromArgb(255, 72, 96));
        using var mutedBr = new SolidBrush(Color.FromArgb(128, 142, 168));

        g.DrawString("OpenCraft", titleFont, whiteBr, 24, 96);
        g.DrawString($"STUDIO v{Program.AppVersion}  •  MIT", subFont, cyanBr, 25, 122);

        // 4-step live checklist
        string[] steps = ["1. Configuration", "2. Extraction GPU", "3. Presets & Drafts", "4. Prêt à créer"];
        using var stepFont = new Font("Segoe UI", 9.3f);
        using var stepBold = new Font("Segoe UI Semibold", 9.3f, FontStyle.Bold);

        for (int i = 0; i < steps.Length; i++)
        {
            int sy = 178 + i * 38;
            bool done = i < _activeStep || _finished;
            bool active = i == _activeStep && !_finished;

            Color dotCol = done ? Color.FromArgb(16, 232, 138)
                : active ? Color.FromArgb(255, 45, 70)
                : Color.FromArgb(46, 54, 74);

            using var dotBr = new SolidBrush(dotCol);
            g.FillEllipse(dotBr, 26, sy + 3, 12, 12);

            if (i < steps.Length - 1)
            {
                using var linePen = new Pen(done ? Color.FromArgb(16, 185, 129) : Color.FromArgb(36, 42, 58), 1.5f);
                g.DrawLine(linePen, 32, sy + 16, 32, sy + 38);
            }

            g.DrawString(steps[i], active || done ? stepBold : stepFont, active ? cyanBr : done ? whiteBr : mutedBr, 48, sy);
        }

        // Bottom capabilities badges
        using var capFont = new Font("Segoe UI", 8.2f);
        g.DrawString("INCLUS DANS LA SUITE V8", new Font("Segoe UI Semibold", 7.6f, FontStyle.Bold), mutedBr, 24, 386);
        g.DrawString("• 106 Transitions & 61 Effets GPU", capFont, mutedBr, 24, 408);
        g.DrawString("• 98 Polices, 32 LUTs & IA Couleur", capFont, mutedBr, 24, 428);
        g.DrawString("• Caméras Pro, Thèmes RGB & Android", capFont, mutedBr, 24, 448);
    }

    private async void OnPrimaryButtonClickAsync(object? sender, EventArgs e)
    {
        if (_finished)
        {
            LaunchInstalledApp();
            Close();
            return;
        }

        _btnInstall.Enabled = false;
        _btnCancel.Enabled = false;
        _txtInstallDir.Enabled = false;
        _txtDraftsDir.Enabled = false;
        _chkShortcuts.Enabled = false;
        _activeStep = 1;
        _leftRail.Invalidate();

        string installDir = _txtInstallDir.Text.Trim();
        string draftsDir = _txtDraftsDir.Text.Trim();
        bool shortcuts = _chkShortcuts.Checked;

        var progress = new Progress<(int Percent, string Message)>(p =>
        {
            _progressBar.Value = p.Percent;
            _lblStatus.Text = p.Message;
            _lblPercent.Text = $"{p.Percent} %";
            int newStep = p.Percent >= 100 ? 3 : p.Percent >= 82 ? 2 : 1;
            if (newStep != _activeStep)
            {
                _activeStep = newStep;
                _leftRail.Invalidate();
            }
        });

        try
        {
            await Task.Run(() => Program.PerformInstall(installDir, draftsDir, shortcuts, progress));
            _finished = true;
            _activeStep = 3;
            _installedExePath = Path.Combine(installDir, "OpenCraftStudio.exe");
            _leftRail.Invalidate();

            if (_chkLaunchAfter.Checked)
            {
                LaunchInstalledApp();
                Close();
                return;
            }

            _btnInstall.Text = "Lancer OpenCraft Studio";
            _btnInstall.Enabled = true;
            _btnCancel.Text = "Fermer";
            _btnCancel.Enabled = true;
        }
        catch (Exception ex)
        {
            _btnInstall.Enabled = true;
            _btnCancel.Enabled = true;
            _txtInstallDir.Enabled = true;
            _txtDraftsDir.Enabled = true;
            _chkShortcuts.Enabled = true;
            _lblStatus.Text = $"Erreur : {ex.Message}";
            _lblStatus.ForeColor = Color.FromArgb(244, 63, 94);
        }
    }

    private void LaunchInstalledApp()
    {
        if (!string.IsNullOrWhiteSpace(_installedExePath) && File.Exists(_installedExePath))
        {
            Process.Start(new ProcessStartInfo(_installedExePath)
            {
                WorkingDirectory = Path.GetDirectoryName(_installedExePath)!,
                UseShellExecute = true
            });
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo?.Dispose();
        base.Dispose(disposing);
    }

    private sealed class StudioProgressBar : Control
    {
        private int _value;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set { _value = Math.Clamp(value, 0, 100); Invalidate(); }
        }

        public StudioProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;

            using var trackBr = new SolidBrush(Color.FromArgb(26, 31, 44));
            FillRound(g, trackBr, new RectangleF(0, 0, Width, Height), Height / 2f);

            if (_value > 0)
            {
                float fillW = Math.Max(Height, Width * (_value / 100f));
                using var grad = new LinearGradientBrush(new PointF(0, 0), new PointF(Width, 0),
                    Color.FromArgb(255, 45, 70), Color.FromArgb(124, 58, 237));
                FillRound(g, grad, new RectangleF(0, 0, fillW, Height), Height / 2f);
            }
        }

        private static void FillRound(Graphics g, Brush brush, RectangleF rect, float radius)
        {
            float d = radius * 2f;
            using var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(brush, path);
        }
    }
}
