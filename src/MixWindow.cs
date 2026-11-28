using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SpeedEditorKeys
{
    sealed class MixWindow : Form
    {
        readonly string profile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ResolveMix.ini");
        readonly DataGridView grid = new DataGridView();
        readonly Label status = new Label();
        readonly Button start = new Button { Text = "Enable mappings", AutoSize = true };
        readonly Button save = new Button { Text = "Save", AutoSize = true };
        readonly Button elevate = new Button { Text = "Run as administrator", AutoSize = true, Visible = false };
        readonly BackgroundWorker worker = new BackgroundWorker { WorkerSupportsCancellation = true, WorkerReportsProgress = true };
        string[] loadedLines;
        bool closeAfterStop;

        public MixWindow()
        {
            Text = "ResolveMix";
            Font = new Font("Segoe UI", 10);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(650, 595);
            MinimumSize = new Size(540, 400);
            BackColor = Color.FromArgb(244, 246, 249);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(22) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            layout.Controls.Add(new Label {
                Text = "Speed Editor - Button mappings",
                Font = new Font("Segoe UI Semibold", 17),
                AutoSize = true, Margin = new Padding(0, 0, 0, 7)
            }, 0, 0);
            layout.Controls.Add(new Label {
                Text = "Enter a shortcut such as F13 or CTRL+J. Leave a field blank for the native function.",
                AutoSize = true, MaximumSize = new Size(600, 0), Margin = new Padding(0, 0, 0, 12)
            }, 0, 1);

            grid.Dock = DockStyle.Fill;
            grid.Margin = Padding.Empty;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.MultiSelect = false;
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Button", HeaderText = "Speed Editor button", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Shortcut", HeaderText = "Keyboard shortcut" });
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(246, 248, 251);
            layout.Controls.Add(grid, 0, 2);

            status.AutoSize = true;
            status.MaximumSize = new Size(600, 0);
            status.Margin = new Padding(0, 13, 0, 6);
            layout.Controls.Add(status, 0, 3);
            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            start.FlatStyle = FlatStyle.Flat;
            start.BackColor = Color.FromArgb(27, 62, 111);
            start.ForeColor = Color.White;
            actions.Controls.Add(start);
            actions.Controls.Add(save);
            layout.Controls.Add(actions, 0, 4);
            layout.Controls.Add(elevate, 0, 5);

            save.Click += delegate { Apply(false); };
            start.Click += delegate {
                if (worker.IsBusy) {
                    worker.CancelAsync();
                    start.Enabled = false;
                    status.Text = "Disabling mappings...";
                } else Apply(true);
            };
            elevate.Click += delegate { RestartElevated(); };
            worker.DoWork += RunSession;
            worker.ProgressChanged += delegate {
                if (!worker.CancellationPending)
                    status.Text = "Active. Switch to DaVinci Resolve to use your mappings.";
            };
            worker.RunWorkerCompleted += SessionEnded;
            FormClosing += OnClosing;
            LoadProfile();
        }

        void LoadProfile()
        {
            var map = new Dictionary<int, int[]>();
            try {
                loadedLines = File.Exists(profile) ? File.ReadAllLines(profile) : new string[0];
                map = MixClient.LoadMap(loadedLines);
                status.Text = "Ready. Open DaVinci Resolve and enable mappings.";
            } catch (Exception ex) {
                status.Text = "Could not load mappings. " + ex.Message;
                save.Enabled = start.Enabled = false;
            }
            foreach (ButtonDef button in Buttons.All) {
                int[] chord;
                int row = grid.Rows.Add(button.Name.Replace('_', ' '),
                    map.TryGetValue(button.Code, out chord) ? Keys.Format(chord) : "");
                grid.Rows[row].Tag = button.Name;
            }
            grid.Sort(grid.Columns[0], ListSortDirection.Ascending);
        }

        void Apply(bool activate)
        {
            grid.EndEdit();
            var lines = new List<string> { "# Empty mappings preserve Resolve's native functions." };
            foreach (DataGridViewRow row in grid.Rows) {
                string value = (Convert.ToString(row.Cells[1].Value) ?? "").Trim();
                if (value.Length == 0) continue;
                try {
                    lines.Add(row.Tag + " = " + Keys.Format(Keys.ParseChord(value)));
                } catch (FormatException ex) {
                    status.Text = row.Cells[0].Value + " · " + ex.Message;
                    grid.CurrentCell = row.Cells[1];
                    return;
                }
            }

            try {
                var map = MixClient.LoadMap(lines.ToArray());
                if (!SameMap(map, MixClient.LoadMap(loadedLines))) {
                    string temporary = profile + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try {
                        File.WriteAllLines(temporary, lines);
                        if (File.Exists(profile) && string.Join("\n", File.ReadAllLines(profile)) != string.Join("\n", loadedLines))
                            throw new IOException("The mapping file was changed outside ResolveMix. Close and reopen this window.");
                        if (File.Exists(profile)) File.Replace(temporary, profile, null);
                        else File.Move(temporary, profile);
                        loadedLines = lines.ToArray();
                    } finally {
                        if (File.Exists(temporary)) File.Delete(temporary);
                    }
                }
                if (!activate) {
                    status.Text = "Mappings saved.";
                    return;
                }
                if (map.Count == 0) {
                    status.Text = "Enter at least one keyboard shortcut.";
                    return;
                }
                grid.ReadOnly = true;
                save.Enabled = false;
                elevate.Visible = false;
                start.Text = "Disable mappings";
                status.Text = "Connecting to DaVinci Resolve...";
                worker.RunWorkerAsync(map);
            } catch (Exception ex) {
                status.Text = ex.Message;
            }
        }

        static bool SameMap(Dictionary<int, int[]> first, Dictionary<int, int[]> second)
        {
            if (first.Count != second.Count) return false;
            foreach (var entry in first) {
                int[] chord;
                if (!second.TryGetValue(entry.Key, out chord) || Keys.Format(chord) != Keys.Format(entry.Value))
                    return false;
            }
            return true;
        }

        void RunSession(object sender, DoWorkEventArgs e)
        {
            var map = (Dictionary<int, int[]>)e.Argument;
            e.Result = MixClient.Run(map, () => worker.CancellationPending, pid => worker.ReportProgress(0), count => {});
            e.Cancel = worker.CancellationPending;
        }

        void SessionEnded(object sender, RunWorkerCompletedEventArgs e)
        {
            if (closeAfterStop) {
                Close();
                return;
            }
            grid.ReadOnly = false;
            grid.Columns[0].ReadOnly = true;
            save.Enabled = start.Enabled = true;
            start.Text = "Enable mappings";

            var win32 = e.Error as Win32Exception;
            if (win32 != null && win32.NativeErrorCode == 5) {
                status.Text = "Filter access denied. Close any running ResolveMix client or run this window as administrator.";
                elevate.Visible = true;
            } else if (win32 != null && (win32.NativeErrorCode == 2 || win32.NativeErrorCode == 1167)) {
                status.Text = "Filter unavailable. Check the USB connection and whether the ResolveMix driver is loaded.";
            } else if (e.Error != null) {
                status.Text = "Connection ended. " + e.Error.Message;
            } else if (e.Cancelled) {
                status.Text = "Mappings disabled.";
            } else {
                status.Text = (bool)e.Result ? "DaVinci Resolve has closed." : "Open DaVinci Resolve and try again.";
            }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (!worker.IsBusy || e.CloseReason == CloseReason.WindowsShutDown) return;
            e.Cancel = true;
            closeAfterStop = true;
            worker.CancelAsync();
            start.Enabled = false;
        }

        void RestartElevated()
        {
            try {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" });
                Close();
            } catch (Win32Exception ex) {
                status.Text = ex.Message;
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var window = new MixWindow()) {
                if (args.Length == 2 && args[0] == "--shot") {
                    window.StartPosition = FormStartPosition.Manual;
                    window.Location = new Point(-10000, -10000);
                    window.Show();
                    Application.DoEvents();
                    using (var bitmap = new Bitmap(window.Width, window.Height)) {
                        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                    return;
                }
                Application.Run(window);
            }
        }
    }
}
