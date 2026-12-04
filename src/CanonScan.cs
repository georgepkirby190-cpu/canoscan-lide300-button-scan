using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CanonScan
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            AppSettings settings = AppSettings.Load();

            // Launched by a scanner button (STI passes /StiDevice:... /StiEvent:...).
            // No arguments at all = open settings from a shortcut.
            bool scanMode = args != null && args.Length > 0;

            if (!scanMode)
            {
                Application.Run(new SettingsForm(settings));
                return;
            }

            AppSettings.Log("LAUNCH " + Environment.CommandLine);

            // Right-hand pair (COPY, SEND) opens settings; PDF and AUTO SCAN scan.
            if (IsSettingsButton(args))
            {
                bool onlyInstance;
                using (Mutex settingsGuard = new Mutex(false, "CanonScanSettings"))
                {
                    onlyInstance = settingsGuard.WaitOne(0);
                    if (onlyInstance)
                    {
                        try { Application.Run(new SettingsForm(settings)); }
                        finally { try { settingsGuard.ReleaseMutex(); } catch { } }
                    }
                }
                return;
            }

            bool owned;
            using (Mutex guard = new Mutex(false, "CanonScanButtonScan"))
            {
                // If a scan is already in progress, wait briefly for it to finish
                // (e.g. the user pressed a button twice) instead of silently doing nothing.
                owned = guard.WaitOne(8000);
                if (!owned)
                {
                    return;
                }
                try
                {
                    Application.Run(new ScanForm(settings));
                }
                finally
                {
                    try { guard.ReleaseMutex(); } catch { }
                }
            }
        }

        // COPY = PushButtonPushed3 = {B821B409-6D09-4eb1-8ADC-F6A095DBE25F}
        // SEND = PushButtonPushed4 = {717FB8A0-E84C-4e4e-974D-249A676CF99D}
        // The STI monitor may pass the event name or the event GUID, so match both.
        static bool IsSettingsButton(string[] args)
        {
            string joined = string.Join(" ", args).ToLowerInvariant().Replace("{", "").Replace("}", "");
            if (joined.Contains("pushed3") || joined.Contains("pushed4")) return true;
            if (joined.Contains("b821b409-6d09-4eb1-8adc-f6a095dbe25f")) return true;
            if (joined.Contains("717fb8a0-e84c-4e4e-974d-249a676cf99d")) return true;
            if (joined.Contains("copy button") || joined.Contains("send button")) return true;
            return false;
        }
    }

    class AppSettings
    {
        public int Dpi = 600;
        public string ColorMode = "color";     // color | gray | bw
        public string PageSize = "a4";
        public string Driver = "auto";         // auto | wia | twain
        public string OutputFolder = "";       // defaults to Pictures\Scans
        public bool OpenInKrita = false;
        public string Device = "CanoScan LiDE 300";
        public string Naps2Path = @"C:\Program Files\NAPS2\NAPS2.Console.exe";
        public string KritaPath = "";

        public static string DefaultOutputFolder
        {
            get
            {
                string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                return Path.Combine(pics, "Scans");
            }
        }

        public static string BaseDir
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
        }

        public static string IniPath
        {
            get { return Path.Combine(BaseDir, "settings.ini"); }
        }

        public static string LogPath
        {
            get { return Path.Combine(BaseDir, "scan.log"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (File.Exists(IniPath))
                {
                    foreach (string raw in File.ReadAllLines(IniPath))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                        string val = line.Substring(eq + 1).Trim();
                        switch (key)
                        {
                            case "dpi": s.Dpi = ParseInt(val, s.Dpi); break;
                            case "color": s.ColorMode = val.ToLowerInvariant(); break;
                            case "pagesize": s.PageSize = val; break;
                            case "driver": s.Driver = val.ToLowerInvariant(); break;
                            case "output": s.OutputFolder = val; break;
                            case "openkrita": s.OpenInKrita = (val == "1" || val.ToLowerInvariant() == "true"); break;
                            case "device": s.Device = val; break;
                            case "naps2": s.Naps2Path = val; break;
                            case "krita": s.KritaPath = val; break;
                        }
                    }
                }
            }
            catch { }

            if (s.Dpi < 75) s.Dpi = 75;
            if (s.Dpi > 2400) s.Dpi = 2400;
            s.OutputFolder = Environment.ExpandEnvironmentVariables(s.OutputFolder);
            if (string.IsNullOrEmpty(s.OutputFolder)) s.OutputFolder = DefaultOutputFolder;
            if (string.IsNullOrEmpty(s.KritaPath)) s.KritaPath = FindKrita();
            if (string.IsNullOrEmpty(s.Naps2Path) || !File.Exists(s.Naps2Path))
            {
                string found = FindNaps2();
                if (found != null) s.Naps2Path = found;
            }
            return s;
        }

        public static string FindNaps2()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\NAPS2\NAPS2.Console.exe",
                @"C:\Program Files (x86)\NAPS2\NAPS2.Console.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\NAPS2\NAPS2.Console.exe")
            };
            foreach (string c in candidates) if (File.Exists(c)) return c;
            return null;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# CanonScan LiDE 300 button-scan settings");
            sb.AppendLine("[scan]");
            sb.AppendLine("dpi=" + Dpi.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("color=" + ColorMode);
            sb.AppendLine("pagesize=" + PageSize);
            sb.AppendLine("driver=" + Driver);
            sb.AppendLine("output=" + OutputFolder);
            sb.AppendLine("openkrita=" + (OpenInKrita ? "1" : "0"));
            sb.AppendLine("device=" + Device);
            sb.AppendLine("naps2=" + Naps2Path);
            sb.AppendLine("krita=" + KritaPath);
            File.WriteAllText(IniPath, sb.ToString(), Encoding.UTF8);
        }

        static int ParseInt(string s, int fallback)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        public static string FindKrita()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\Krita (x64)\bin\krita.exe",
                @"C:\Program Files\Krita (x86)\bin\krita.exe",
                @"C:\Program Files\Krita\bin\krita.exe"
            };
            foreach (string c in candidates) if (File.Exists(c)) return c;
            return "";
        }

        public static void Log(string message)
        {
            try
            {
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch { }
        }
    }

    static class ScanRunner
    {
        // NAPS2 console bitdepth names
        public static string BitDepth(string mode)
        {
            if (mode == "gray") return "gray";
            if (mode == "bw") return "bw";
            return "color";
        }

        public static string PageArg(string page)
        {
            if (page == "letter") return "letter";
            if (page == "a5") return "a5";
            if (page == "full") return "8.5x11.69in";
            return "a4";
        }

        // The WIA driver caps at 600 dpi; above that Canon's ScanGear TWAIN driver
        // is required. "auto" picks the right one for the requested resolution.
        public static string ResolveDriver(AppSettings s)
        {
            if (s.Driver == "wia") return "wia";
            if (s.Driver == "twain") return "twain";
            return s.Dpi > 600 ? "twain" : "wia";
        }

        public static string BuildArguments(AppSettings s, string output)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("-v ");
            sb.Append("--driver " + ResolveDriver(s) + " ");
            sb.Append("--device \"" + s.Device + "\" ");
            sb.Append("--source glass ");
            sb.Append("--pagesize " + PageArg(s.PageSize) + " ");
            sb.Append("--dpi " + s.Dpi.ToString(CultureInfo.InvariantCulture) + " ");
            sb.Append("--bitdepth " + BitDepth(s.ColorMode) + " ");
            sb.Append("-f ");
            sb.Append("-o \"" + output + "\"");
            return sb.ToString();
        }

        public static string UniquePath(string folder, DateTime stamp)
        {
            string baseName = "scan_" + stamp.ToString("yyyy-MM-dd_HH-mm-ss");
            string path = Path.Combine(folder, baseName + ".png");
            int n = 2;
            while (File.Exists(path))
            {
                path = Path.Combine(folder, baseName + "_" + n.ToString(CultureInfo.InvariantCulture) + ".png");
                n++;
            }
            return path;
        }
    }

    class ScanForm : Form
    {
        readonly AppSettings settings;
        readonly Label status;
        readonly Label detail;
        readonly ProgressBar bar;
        readonly Button cancelButton;
        readonly Button openButton;
        readonly System.Windows.Forms.Timer closeTimer;
        Process scanProcess;
        string savedPath;
        volatile bool finished;

        public ScanForm(AppSettings s)
        {
            settings = s;

            Text = "CanoScan LiDE 300";
            ClientSize = new Size(430, 132);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;

            status = new Label();
            status.Text = "Scanning...";
            status.AutoSize = false;
            status.Bounds = new Rectangle(16, 16, 398, 22);
            status.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            Controls.Add(status);

            detail = new Label();
            detail.Text = Describe(settings) + "\nPlease wait, do not open the lid.";
            detail.AutoSize = false;
            detail.Bounds = new Rectangle(16, 42, 398, 34);
            detail.ForeColor = Color.FromArgb(80, 80, 80);
            Controls.Add(detail);

            bar = new ProgressBar();
            bar.Bounds = new Rectangle(16, 80, 398, 12);
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 30;
            Controls.Add(bar);

            cancelButton = new Button();
            cancelButton.Text = "Cancel";
            cancelButton.Bounds = new Rectangle(334, 98, 80, 24);
            cancelButton.Click += delegate { CancelScan(); };
            Controls.Add(cancelButton);

            openButton = new Button();
            openButton.Text = "Open folder";
            openButton.Bounds = new Rectangle(244, 98, 84, 24);
            openButton.Visible = false;
            openButton.Click += delegate { OpenFolder(); };
            Controls.Add(openButton);

            closeTimer = new System.Windows.Forms.Timer();
            closeTimer.Interval = 5000;
            closeTimer.Tick += delegate { closeTimer.Stop(); Close(); };

            FormClosing += delegate
            {
                if (!finished && scanProcess != null)
                {
                    try { scanProcess.Kill(); } catch { }
                }
            };
        }

        static string ColorName(string mode)
        {
            if (mode == "gray") return "grayscale";
            if (mode == "bw") return "black & white";
            return "color";
        }

        static string Describe(AppSettings s)
        {
            return string.Format("{0} dpi {1}, {2}", s.Dpi, ColorName(s.ColorMode), ScanRunner.PageArg(s.PageSize));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Thread t = new Thread(RunScan);
            t.IsBackground = true;
            t.Start();
        }

        void SetStatus(string main, string sub)
        {
            if (IsDisposed) return;
            status.Text = main;
            detail.Text = sub;
        }

        void RunScan()
        {
            string output = null;
            string error = null;
            DateTime stamp = DateTime.Now;
            try
            {
                if (!File.Exists(settings.Naps2Path))
                    throw new Exception("NAPS2 console not found at " + settings.Naps2Path);

                Directory.CreateDirectory(settings.OutputFolder);
                output = ScanRunner.UniquePath(settings.OutputFolder, stamp);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = settings.Naps2Path;
                psi.Arguments = ScanRunner.BuildArguments(settings, output);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.WorkingDirectory = Path.GetDirectoryName(settings.Naps2Path);

                AppSettings.Log("START " + psi.Arguments);
                AppSettings.Log("  context: user=" + Environment.UserName +
                    " session=" + Process.GetCurrentProcess().SessionId +
                    " interactive=" + Environment.UserInteractive);

                StringBuilder err = new StringBuilder();
                Process p = new Process();
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs ev)
                {
                    if (!string.IsNullOrEmpty(ev.Data)) AppSettings.Log("  out: " + ev.Data);
                };
                p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs ev)
                {
                    if (!string.IsNullOrEmpty(ev.Data))
                    {
                        err.AppendLine(ev.Data);
                        AppSettings.Log("  err: " + ev.Data);
                    }
                };

                scanProcess = p;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                // Expected scan time grows with the square of the resolution.
                double expected = Math.Pow(settings.Dpi / 600.0, 2.0) * 40.0;
                int timeoutMs = (int)((expected * 2.0 + 90.0) * 1000.0);
                bool exited = p.WaitForExit(timeoutMs);
                if (!exited)
                {
                    try { p.Kill(); } catch { }
                    try { p.WaitForExit(5000); } catch { }
                    error = "The scan did not finish within " + (timeoutMs / 1000) +
                        " seconds and was stopped. Check the scanner is connected, then try again.";
                }

                int code = exited ? p.ExitCode : -1;
                p.Dispose();
                scanProcess = null;

                if (code != 0 || !File.Exists(output))
                {
                    error = error ?? ("NAPS2 exited with code " + code + ".");
                    if (err.Length > 0) error += "\n\n" + err.ToString().Trim();
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            finished = true;
            AppSettings.Log(error == null ? "OK " + output : "FAIL " + error);

            try
            {
                BeginInvoke(new Action(delegate { ShowResult(output, error); }));
            }
            catch { }
        }

        void ShowResult(string output, string error)
        {
            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 100;

            if (error != null)
            {
                status.Text = "Scan failed";
                status.ForeColor = Color.FromArgb(180, 30, 30);
                detail.Text = FirstLines(error, 3);
                cancelButton.Text = "Close";
                cancelButton.Bounds = new Rectangle(334, 98, 80, 24);
                System.Media.SystemSounds.Hand.Play();
                return;
            }

            savedPath = output;
            FileInfo fi = new FileInfo(output);
            status.Text = "Saved";
            status.ForeColor = Color.FromArgb(20, 110, 40);
            detail.Text = string.Format("{0}\n{1} MB - {2}", Path.GetFileName(output),
                (fi.Length / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture), Describe(settings));
            System.Media.SystemSounds.Asterisk.Play();

            openButton.Visible = true;
            cancelButton.Text = "Close";
            cancelButton.Bounds = new Rectangle(334, 98, 80, 24);

            if (settings.OpenInKrita && !string.IsNullOrEmpty(settings.KritaPath))
            {
                try { Process.Start(settings.KritaPath, "\"" + output + "\""); } catch { }
            }

            closeTimer.Start();
        }

        static string FirstLines(string text, int count)
        {
            string[] lines = text.Replace("\r", "").Split('\n');
            StringBuilder sb = new StringBuilder();
            int used = 0;
            foreach (string l in lines)
            {
                if (l.Trim().Length == 0) continue;
                if (used >= count) break;
                if (sb.Length > 0) sb.Append(" ");
                sb.Append(l.Trim());
                used++;
            }
            return sb.ToString();
        }

        void OpenFolder()
        {
            if (savedPath != null && File.Exists(savedPath))
            {
                Process.Start("explorer.exe", "/select,\"" + savedPath + "\"");
            }
        }

        void CancelScan()
        {
            if (!finished && scanProcess != null)
            {
                try { scanProcess.Kill(); } catch { }
                AppSettings.Log("CANCELLED by user");
            }
            Close();
        }
    }

    class SettingsForm : Form
    {
        readonly AppSettings settings;
        ComboBox dpiBox;
        ComboBox colorBox;
        ComboBox sizeBox;
        TextBox folderBox;
        CheckBox kritaBox;
        ComboBox driverBox;
        Label freeLabel;

        public SettingsForm(AppSettings s)
        {
            settings = s;

            Text = "CanoScan LiDE 300 - Scan Settings";
            ClientSize = new Size(452, 342);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;

            Label title = new Label();
            title.Text = "One-press scan settings";
            title.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            title.Bounds = new Rectangle(16, 12, 400, 26);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "PDF / AUTO SCAN scan.  COPY / SEND open this window.";
            sub.ForeColor = Color.FromArgb(90, 90, 90);
            sub.Bounds = new Rectangle(18, 40, 410, 18);
            Controls.Add(sub);

            int y = 74;
            AddLabel("Resolution", 18, y);
            dpiBox = new ComboBox();
            dpiBox.DropDownStyle = ComboBoxStyle.DropDown;
            dpiBox.Bounds = new Rectangle(140, y - 3, 110, 24);
            dpiBox.Items.AddRange(new object[] { "150", "300", "600", "1200", "2400" });
            dpiBox.Text = s.Dpi.ToString(CultureInfo.InvariantCulture);
            Controls.Add(dpiBox);

            Label dpiHint = new Label();
            dpiHint.Text = "dpi  (600 = documents, 1200-2400 = art/photos)";
            dpiHint.ForeColor = Color.FromArgb(110, 110, 110);
            dpiHint.Bounds = new Rectangle(258, y - 1, 190, 20);
            Controls.Add(dpiHint);

            y += 34;
            AddLabel("Colour", 18, y);
            colorBox = new ComboBox();
            colorBox.DropDownStyle = ComboBoxStyle.DropDownList;
            colorBox.Bounds = new Rectangle(140, y - 3, 110, 24);
            colorBox.Items.AddRange(new object[] { "Color", "Grayscale", "Black & white" });
            colorBox.SelectedIndex = s.ColorMode == "gray" ? 1 : (s.ColorMode == "bw" ? 2 : 0);
            Controls.Add(colorBox);

            y += 34;
            AddLabel("Page size", 18, y);
            sizeBox = new ComboBox();
            sizeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            sizeBox.Bounds = new Rectangle(140, y - 3, 200, 24);
            sizeBox.Items.AddRange(new object[]
            {
                "A4 (210 x 297 mm)",
                "Letter (8.5 x 11 in)",
                "A5 (148 x 210 mm)",
                "Whole glass (216 x 297 mm)"
            });
            if (s.PageSize == "letter") sizeBox.SelectedIndex = 1;
            else if (s.PageSize == "a5") sizeBox.SelectedIndex = 2;
            else if (s.PageSize == "full") sizeBox.SelectedIndex = 3;
            else sizeBox.SelectedIndex = 0;
            Controls.Add(sizeBox);

            y += 34;
            AddLabel("Save to", 18, y);
            folderBox = new TextBox();
            folderBox.Bounds = new Rectangle(140, y - 3, 232, 24);
            folderBox.Text = s.OutputFolder;
            folderBox.TextChanged += delegate { UpdateFree(); };
            Controls.Add(folderBox);

            Button browse = new Button();
            browse.Text = "...";
            browse.Bounds = new Rectangle(378, y - 4, 54, 25);
            browse.Click += delegate { BrowseFolder(); };
            Controls.Add(browse);

            y += 26;
            freeLabel = new Label();
            freeLabel.Bounds = new Rectangle(140, y, 292, 18);
            freeLabel.ForeColor = Color.FromArgb(110, 110, 110);
            Controls.Add(freeLabel);

            y += 28;
            kritaBox = new CheckBox();
            kritaBox.Text = "Open each scan in Krita";
            kritaBox.Bounds = new Rectangle(140, y, 250, 22);
            kritaBox.Checked = s.OpenInKrita;
            Controls.Add(kritaBox);

            y += 32;
            AddLabel("Scan engine", 18, y);
            driverBox = new ComboBox();
            driverBox.DropDownStyle = ComboBoxStyle.DropDownList;
            driverBox.Bounds = new Rectangle(140, y - 3, 210, 24);
            driverBox.Items.AddRange(new object[]
            {
                "Auto (WIA up to 600, TWAIN above)",
                "WIA only (max 600 dpi)",
                "TWAIN / ScanGear (up to 2400)"
            });
            driverBox.SelectedIndex = s.Driver == "wia" ? 1 : (s.Driver == "twain" ? 2 : 0);
            Controls.Add(driverBox);

            Button save = new Button();
            save.Text = "Save";
            save.Bounds = new Rectangle(252, 300, 88, 30);
            save.Click += delegate { SaveSettings(); };
            Controls.Add(save);

            Button scan = new Button();
            scan.Text = "Scan now";
            scan.Bounds = new Rectangle(152, 300, 92, 30);
            scan.Click += delegate
            {
                if (!SaveSettings()) return;
                ScanForm f = new ScanForm(settings);
                f.ShowDialog(this);
            };
            Controls.Add(scan);

            Button close = new Button();
            close.Text = "Close";
            close.Bounds = new Rectangle(350, 300, 84, 30);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            AcceptButton = save;
            UpdateFree();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            BringToFront();
        }

        void AddLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Bounds = new Rectangle(x, y, 120, 20);
            Controls.Add(l);
        }

        void BrowseFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Where should scans be saved?";
                d.SelectedPath = folderBox.Text;
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    folderBox.Text = d.SelectedPath;
                }
            }
        }

        void UpdateFree()
        {
            try
            {
                string root = Path.GetPathRoot(folderBox.Text);
                if (root == null || root.Length == 0) { freeLabel.Text = ""; return; }
                DriveInfo di = new DriveInfo(root);
                if (!di.IsReady) { freeLabel.Text = "drive not ready"; return; }
                freeLabel.Text = string.Format("{0} free on {1}", NiceSize(di.AvailableFreeSpace), di.Name);
            }
            catch { freeLabel.Text = ""; }
        }

        static string NiceSize(long bytes)
        {
            double gb = bytes / 1073741824.0;
            if (gb >= 1.0) return gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            return (bytes / 1048576.0).ToString("0", CultureInfo.InvariantCulture) + " MB";
        }

        bool SaveSettings()
        {
            int dpi;
            if (!int.TryParse(dpiBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out dpi)
                || dpi < 75 || dpi > 2400)
            {
                MessageBox.Show(this, "Resolution must be a number from 75 to 2400.", "CanoScan",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dpiBox.Focus();
                return false;
            }

            string folder = folderBox.Text.Trim();
            if (folder.Length == 0)
            {
                MessageBox.Show(this, "Choose a folder for scans.", "CanoScan",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            try { Directory.CreateDirectory(folder); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Cannot use that folder:\n" + ex.Message, "CanoScan",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            settings.Dpi = dpi;
            settings.ColorMode = colorBox.SelectedIndex == 1 ? "gray" : (colorBox.SelectedIndex == 2 ? "bw" : "color");
            settings.PageSize = sizeBox.SelectedIndex == 1 ? "letter" : (sizeBox.SelectedIndex == 2 ? "a5" : (sizeBox.SelectedIndex == 3 ? "full" : "a4"));
            settings.OutputFolder = folder;
            settings.OpenInKrita = kritaBox.Checked;
            settings.Driver = driverBox.SelectedIndex == 1 ? "wia" : (driverBox.SelectedIndex == 2 ? "twain" : "auto");

            try
            {
                settings.Save();
                AppSettings.Log("SETTINGS dpi=" + settings.Dpi + " color=" + settings.ColorMode +
                    " size=" + settings.PageSize + " out=" + settings.OutputFolder +
                    " krita=" + settings.OpenInKrita);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not save settings:\n" + ex.Message, "CanoScan",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }
    }
}
