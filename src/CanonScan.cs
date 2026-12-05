using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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
        public bool Rotate180 = false;
        public string Device = "CanoScan LiDE 300";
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
                            case "rotate": s.Rotate180 = (val == "180" || val == "1" || val.ToLowerInvariant() == "true"); break;
                            case "device": s.Device = val; break;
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
            return s;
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
            sb.AppendLine("rotate=" + (Rotate180 ? "180" : "0"));
            sb.AppendLine("device=" + Device);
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
        public static string PageLabel(string page)
        {
            if (page == "letter") return "Letter";
            if (page == "a5") return "A5";
            if (page == "full") return "whole glass";
            return "A4";
        }

        // Printable area in inches for the WIA backend.
        public static void PageInches(string page, out double width, out double height)
        {
            switch (page)
            {
                case "letter": width = 8.5; height = 11.0; break;
                case "a5": width = 5.83; height = 8.27; break;
                case "full": width = 8.5; height = 11.69; break;
                default: width = 8.27; height = 11.69; break;
            }
        }

        // The WIA driver caps at 600 dpi; above that Canon's ScanGear TWAIN driver
        // is required. "auto" picks the right one for the requested resolution.
        public static string ResolveDriver(AppSettings s)
        {
            if (s.Driver == "wia") return "wia";
            if (s.Driver == "twain") return "twain";
            return s.Dpi > 600 ? "twain" : "wia";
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

    // Native WIA scanning. Talks to the driver directly through COM late binding,
    // so no external scanner application is needed up to 600 dpi (the WIA limit).
    static class WiaScan
    {
        static object Get(object target, string name)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);
        }

        static object Call(object target, string name, params object[] args)
        {
            return target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args);
        }

        // COM collections expose Item as a parameterised *property*, so it has to
        // be read with GetProperty even though it takes arguments.
        static object Indexed(object target, string name, params object[] args)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, args);
        }

        static void Set(object target, string name, object value)
        {
            target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new object[] { value });
        }

        static ArrayList DeviceInfos()
        {
            ArrayList list = new ArrayList();
            Type managerType = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (managerType == null) return list;
            object manager = Activator.CreateInstance(managerType);
            object infos = Get(manager, "DeviceInfos");
            int count = Convert.ToInt32(Get(infos, "Count"));
            for (int i = 1; i <= count; i++)
            {
                list.Add(Indexed(infos, "Item", i));
            }
            return list;
        }

        static string NameOf(object deviceInfo)
        {
            try
            {
                object properties = Get(deviceInfo, "Properties");
                object name = Indexed(properties, "Item", "Name");
                return Convert.ToString(Get(name, "Value"));
            }
            catch { return null; }
        }

        public static string FindDeviceName()
        {
            foreach (object info in DeviceInfos())
            {
                string name = NameOf(info);
                if (name != null && name.IndexOf("CanoScan", StringComparison.OrdinalIgnoreCase) >= 0)
                    return name;
            }
            return null;
        }

        static object Connect(out string deviceName)
        {
            foreach (object info in DeviceInfos())
            {
                string name = NameOf(info);
                if (name == null) continue;
                if (name.IndexOf("CanoScan", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    deviceName = name;
                    return Call(info, "Connect");
                }
            }
            deviceName = null;
            return null;
        }

        static object FindProperty(object properties, int id)
        {
            int count = Convert.ToInt32(Get(properties, "Count"));
            for (int i = 1; i <= count; i++)
            {
                object property = Indexed(properties, "Item", i);
                if (Convert.ToInt32(Get(property, "PropertyID")) == id) return property;
            }
            return null;
        }

        static void SetProperty(object properties, int id, object value, bool required)
        {
            object property = FindProperty(properties, id);
            if (property == null)
            {
                if (required) throw new Exception("The scanner does not support setting property " + id + ".");
                return;
            }
            try
            {
                Set(property, "Value", value);
            }
            catch (Exception ex)
            {
                if (required) throw new Exception("Could not set property " + id + ": " + ex.Message);
                AppSettings.Log("  wia: property " + id + " rejected (" + ex.Message + ")");
            }
        }

        static int ClampToMax(object properties, int id, int value)
        {
            object property = FindProperty(properties, id);
            if (property == null) return value;
            try
            {
                int max = Convert.ToInt32(Get(property, "SubTypeMax"));
                if (max > 0 && value > max) return max;
            }
            catch { }
            return value;
        }

        static int DataType(string colour)
        {
            if (colour == "bw") return 1;    // WIA_IPA_DATATYPE: threshold
            if (colour == "gray") return 2;  // grayscale
            return 3;                        // colour
        }

        public static void Scan(AppSettings s, string outputPath, Action<string> status)
        {
            AppSettings.Log("  wia: opening device manager");
            string deviceName;
            object device = Connect(out deviceName);
            if (device == null)
                throw new Exception("No Canon scanner found over WIA. Check it is plugged in and switched on.");

            AppSettings.Log("  wia: connected to " + deviceName);

            object items = Get(device, "Items");
            object item = Indexed(items, "Item", 1);
            object properties = Get(item, "Properties");
            AppSettings.Log("  wia: scan item ready");

            if (status != null) status("Configuring " + s.Dpi + " dpi...");
            SetProperty(properties, 4103, DataType(s.ColorMode), true);   // data type
            SetProperty(properties, 6147, s.Dpi, true);                   // x resolution
            SetProperty(properties, 6148, s.Dpi, true);                   // y resolution
            SetProperty(properties, 6149, 0, false);                      // x origin
            SetProperty(properties, 6150, 0, false);                      // y origin

            double widthInches, heightInches;
            ScanRunner.PageInches(s.PageSize, out widthInches, out heightInches);
            int pixelsX = ClampToMax(properties, 6151, (int)Math.Round(widthInches * s.Dpi));
            int pixelsY = ClampToMax(properties, 6152, (int)Math.Round(heightInches * s.Dpi));
            SetProperty(properties, 6151, pixelsX, true);                 // x extent
            SetProperty(properties, 6152, pixelsY, true);                 // y extent

            if (status != null) status("Scanning...");
            object image = Call(item, "Transfer");
            if (image == null) throw new Exception("The scanner returned no image. Try again.");

            int width = Convert.ToInt32(Get(image, "Width"));
            int height = Convert.ToInt32(Get(image, "Height"));
            object fileData = Get(image, "FileData");
            byte[] bytes = (byte[])Get(fileData, "BinaryData");
            AppSettings.Log("  wia image " + width + "x" + height + ", " + bytes.Length + " bytes");

            if (status != null) status("Saving...");
            using (MemoryStream stream = new MemoryStream(bytes))
            using (Image bitmap = Image.FromStream(stream))
            {
                // The driver returns the page as laid on the glass. Rotate when the
                // page is placed with its bottom edge at the button side.
                if (s.Rotate180) bitmap.RotateFlip(RotateFlipType.Rotate180FlipNone);
                bitmap.Save(outputPath, ImageFormat.Png);
            }
        }
    }

    // Turns a raw exception into something a user can act on, while keeping the
    // original text available under "Details".
    class ScanFailure
    {
        public string Title;
        public string Hint;
        public string Detail;

        static bool Has(string text, string needle)
        {
            return text != null && text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static ScanFailure From(Exception ex)
        {
            Exception inner = ex;
            while ((inner is TargetInvocationException) && inner.InnerException != null)
                inner = inner.InnerException;

            ScanFailure f = new ScanFailure();
            f.Detail = inner.ToString();
            f.Title = "Scan failed";
            f.Hint = "The details below may help. They are also saved to scan.log.";

            string message = inner.Message ?? string.Empty;
            int code = (inner is COMException) ? ((COMException)inner).HResult : 0;

            if (Has(message, "TwainScan.exe is missing"))
            {
                f.Title = "Installation incomplete";
                f.Hint = "Run setup.bat to rebuild the program files.";
            }
            else if (code == unchecked((int)0x80210015) || Has(message, "No Canon scanner found over WIA"))
            {
                f.Title = "Scanner not found";
                f.Hint = "Check the USB cable and that the scanner is switched on, then try again.";
            }
            else if (Has(message, "No Canon TWAIN data source"))
            {
                f.Title = "High-resolution driver not installed";
                f.Hint = "Run setup.bat and choose to install high-resolution support, or scan at 600 dpi or less.";
            }
            else if (code == unchecked((int)0x80210006) || Has(message, "could not be opened") || Has(message, "busy"))
            {
                f.Title = "Scanner is busy";
                f.Hint = "Another program is using the scanner. Close it and press the button again.";
            }
            else if (code == unchecked((int)0x80210007))
            {
                f.Title = "Lid is open";
                f.Hint = "Close the scanner lid and try again.";
            }
            else if (code == unchecked((int)0x80210002) || code == unchecked((int)0x80210003))
            {
                f.Title = "Paper problem";
                f.Hint = "Check the page is flat on the glass and try again.";
            }
            else if (Has(message, "never became ready"))
            {
                f.Title = "Scanner is not ready";
                f.Hint = "Check the lid is closed and the scanner is idle, then try again.";
            }
            else if (Has(message, "refused PNG file transfer") || Has(message, "refused the scan format"))
            {
                f.Title = "Scanner driver rejected the format";
                f.Hint = "Reinstall high-resolution support with setup.bat, or scan at 600 dpi or less.";
            }
            else if (Has(message, "wrote no file") || Has(message, "produced no image") || Has(message, "no image"))
            {
                f.Title = "No image received";
                f.Hint = "The driver returned no data. Try again; if it keeps happening, reinstall the driver.";
            }
            else if (Has(message, "not enough space") || Has(message, "disk full"))
            {
                f.Title = "Disk is full";
                f.Hint = "Free space on the output drive, or choose another folder in Settings.";
            }
            else if (Has(message, "Access to the path") || Has(message, "denied"))
            {
                f.Title = "Cannot write the file";
                f.Hint = "The output folder is not writable. Choose another folder in Settings.";
            }
            else if (Has(message, "out of memory"))
            {
                f.Title = "Out of memory";
                f.Hint = "Close other programs, or scan at a lower resolution.";
            }
            else if (Has(message, "did not finish within"))
            {
                f.Title = "Scan took too long";
                f.Hint = "The scan was stopped. Check the scanner and try again, or use a lower resolution.";
            }

            return f;
        }
    }

    class DetailsForm : Form
    {
        public DetailsForm(ScanFailure failure)
        {
            Text = "Scan failure details";
            ClientSize = new Size(620, 366);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Segoe UI", 9f);

            Label title = new Label();
            title.Text = failure.Title;
            title.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            title.Bounds = new Rectangle(14, 12, 590, 24);
            Controls.Add(title);

            Label hint = new Label();
            hint.Text = failure.Hint;
            hint.Bounds = new Rectangle(14, 38, 590, 34);
            hint.ForeColor = Color.FromArgb(80, 80, 80);
            Controls.Add(hint);

            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.TabStop = false;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.Bounds = new Rectangle(14, 78, 592, 248);
            box.Font = new Font("Consolas", 8.5f);
            box.Text = failure.Detail;
            box.SelectionStart = 0;
            box.SelectionLength = 0;
            Controls.Add(box);

            Button copy = new Button();
            copy.Text = "Copy";
            copy.Bounds = new Rectangle(436, 334, 80, 26);
            copy.Click += delegate
            {
                try { Clipboard.SetText(failure.Detail); } catch { }
            };
            Controls.Add(copy);

            Button close = new Button();
            close.Text = "Close";
            close.Bounds = new Rectangle(526, 334, 80, 26);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            AcceptButton = close;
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
        readonly Button detailsButton;
        readonly System.Windows.Forms.Timer closeTimer;
        Process scanProcess;
        string savedPath;
        ScanFailure failure;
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

            detailsButton = new Button();
            detailsButton.Text = "Details";
            detailsButton.Bounds = new Rectangle(16, 98, 80, 24);
            detailsButton.Visible = false;
            detailsButton.Click += delegate
            {
                if (failure != null)
                {
                    using (DetailsForm d = new DetailsForm(failure)) d.ShowDialog(this);
                }
            };
            Controls.Add(detailsButton);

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
            return string.Format("{0} dpi {1}, {2}", s.Dpi, ColorName(s.ColorMode), ScanRunner.PageLabel(s.PageSize));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Thread t = new Thread(RunScan);
            t.IsBackground = true;
            // WIA's automation layer wants a single-threaded apartment.
            try { t.SetApartmentState(ApartmentState.STA); } catch { }
            t.Start();
        }

        void SetStatus(string main, string sub)
        {
            if (IsDisposed) return;
            status.Text = main;
            detail.Text = sub;
        }

        void SetDetail(string text)
        {
            if (IsDisposed) return;
            detail.Text = text;
        }

        void RunScan()
        {
            string output = null;
            string error = null;
            DateTime stamp = DateTime.Now;
            string driver = ScanRunner.ResolveDriver(settings);
            try
            {
                Directory.CreateDirectory(settings.OutputFolder);
                output = ScanRunner.UniquePath(settings.OutputFolder, stamp);

                AppSettings.Log("START " + driver + " dpi=" + settings.Dpi + " color=" + settings.ColorMode +
                    " size=" + settings.PageSize + " -> " + output);
                AppSettings.Log("  context: user=" + Environment.UserName +
                    " session=" + Process.GetCurrentProcess().SessionId +
                    " interactive=" + Environment.UserInteractive);

                if (driver == "wia")
                {
                    WiaScan.Scan(settings, output, delegate(string text) { SetDetail(text); });
                }
                else
                {
                    RunTwain(output);
                }

                if (!File.Exists(output))
                    throw new Exception("The scan finished but no file was written.");
            }
            catch (Exception ex)
            {
                failure = ScanFailure.From(ex);
                error = failure.Title;
                AppSettings.Log("  trace: " + ex);
            }

            finished = true;
            AppSettings.Log(error == null ? "OK " + output : "FAIL " + error);

            try
            {
                BeginInvoke(new Action(delegate { ShowResult(output, failure); }));
            }
            catch { }
        }

        // High-resolution scans go through the small 32-bit TWAIN helper, which
        // lets ScanGear write the image itself (no large buffers in-process).
        void RunTwain(string output)
        {
            string helper = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TwainScan.exe");
            if (!File.Exists(helper))
                throw new Exception("TwainScan.exe is missing next to CanonScan.exe. Run setup.bat to reinstall.");

            // ScanGear writes a BMP; the 64-bit parent converts it to PNG.
            string raw = output + ".bmp";
            if (File.Exists(raw)) { try { File.Delete(raw); } catch { } }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = helper;
            psi.Arguments = "--output \"" + raw + "\" --dpi " + settings.Dpi +
                " --color " + settings.ColorMode + " --page " + settings.PageSize +
                " --device \"" + settings.Device + "\"";
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WorkingDirectory = Path.GetDirectoryName(helper);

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
                p.Dispose();
                scanProcess = null;
                throw new Exception("The scan did not finish within " + (timeoutMs / 1000) +
                    " seconds and was stopped. Check the scanner is connected, then try again.");
            }

            int code = p.ExitCode;
            p.Dispose();
            scanProcess = null;

            if (code != 0)
            {
                try { File.Delete(raw); } catch { }
                string message = err.Length > 0 ? err.ToString().Trim()
                    : "The scan engine failed (exit code " + code + ").";
                throw new Exception(message);
            }

            if (!File.Exists(raw))
                throw new Exception("The scanner reported success but produced no image.");

            try
            {
                SetDetail("Writing PNG...");
                BmpToPng.Convert(raw, output, settings.Rotate180);
            }
            finally
            {
                try { File.Delete(raw); } catch { }
            }
        }

        void ShowResult(string output, ScanFailure problem)
        {
            if (problem != null)
            {
                // Don't leave a completed-looking progress bar on a failure.
                bar.Style = ProgressBarStyle.Continuous;
                bar.Value = 0;
                bar.ForeColor = Color.FromArgb(180, 30, 30);
                status.Text = problem.Title;
                status.ForeColor = Color.FromArgb(180, 30, 30);
                detail.Text = problem.Hint;
                detailsButton.Visible = true;
                openButton.Visible = false;
                cancelButton.Text = "Close";
                cancelButton.Bounds = new Rectangle(334, 98, 80, 24);
                System.Media.SystemSounds.Hand.Play();
                return;
            }

            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 100;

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
        CheckBox rotateBox;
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
            kritaBox.Bounds = new Rectangle(140, y, 184, 22);
            kritaBox.Checked = s.OpenInKrita;
            Controls.Add(kritaBox);

            rotateBox = new CheckBox();
            rotateBox.Text = "Rotate 180 deg";
            rotateBox.Bounds = new Rectangle(330, y, 108, 22);
            rotateBox.Checked = s.Rotate180;
            Controls.Add(rotateBox);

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
            settings.Rotate180 = rotateBox.Checked;
            settings.Driver = driverBox.SelectedIndex == 1 ? "wia" : (driverBox.SelectedIndex == 2 ? "twain" : "auto");

            try
            {
                settings.Save();
                AppSettings.Log("SETTINGS dpi=" + settings.Dpi + " color=" + settings.ColorMode +
                    " size=" + settings.PageSize + " out=" + settings.OutputFolder +
                    " krita=" + settings.OpenInKrita + " rotate=" + (settings.Rotate180 ? "180" : "0"));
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
