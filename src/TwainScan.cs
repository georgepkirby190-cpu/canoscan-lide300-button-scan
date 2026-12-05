using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Drives Canon ScanGear through TWAIN and lets the driver write the PNG itself
// (TWSX_FILE + TWFF_PNG), so nothing large is ever held in this 32-bit process.
//
//   TwainScan.exe --output <file.png> --dpi 1200 --color color|gray|bw
//                 --page a4|letter|a5|full [--device "CanoScan LiDE 300"]
//
// Exit codes: 0 ok, 2 no data source, 3 open failed, 4 capability failed,
//             5 enable failed, 6 transfer failed, 7 no output file, 1 fatal.

static class TwainScan
{
    // TWAIN 2.4 numbering.
    const int DG_CONTROL = 1, DG_IMAGE = 2;
    const int DAT_CAPABILITY = 1, DAT_EVENT = 2, DAT_IDENTITY = 3, DAT_PARENT = 4, DAT_PENDINGXFERS = 5;
    const int DAT_SETUPFILEXFER = 7, DAT_STATUS = 8, DAT_USERINTERFACE = 9, DAT_IMAGEFILEXFER = 0x105;
    const int MSG_OPENDSM = 0x301, MSG_CLOSEDSM = 0x302;
    const int MSG_OPENDS = 0x401, MSG_CLOSEDS = 0x402, MSG_GETFIRST = 4, MSG_GETNEXT = 5;
    const int MSG_GET = 1, MSG_SET = 6, MSG_ENABLEDS = 0x502, MSG_DISABLEDS = 0x501;
    const int MSG_ENDXFER = 0x701, MSG_PROCESSEVENT = 0x601;
    const int ICAP_XFERMECH = 0x0103, ICAP_PIXELTYPE = 0x0101, ICAP_UNITS = 0x0102;
    const int ICAP_XRESOLUTION = 0x1118, ICAP_YRESOLUTION = 0x1119;
    const int ICAP_FRAMES = 0x1114, ICAP_IMAGEFILEFORMAT = 0x010C;
    const ushort TWON_ONEVALUE = 5, TWTY_UINT16 = 4, TWTY_FIX32 = 7, TWTY_FRAME = 8;
    const ushort TWRC_DSEVENT = 4, TWRC_NOTDSEVENT = 5, MSG_XFERREADY = 0x101;
    const int TWSX_FILE = 1, TWFF_PNG = 7;
    const ushort TWPT_BW = 0, TWPT_GRAY = 1, TWPT_RGB = 2;

    [StructLayout(LayoutKind.Sequential, Pack = 2, CharSet = CharSet.Ansi)]
    struct TW_VERSION
    {
        public ushort MajorNum, MinorNum, Language, Country;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string Info;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2, CharSet = CharSet.Ansi)]
    struct TW_IDENTITY
    {
        public TW_VERSION Version;
        public uint Id;
        public ushort ProtocolMajor, ProtocolMinor;
        public uint SupportedGroups;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string ProductFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string ProductName;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_CAPABILITY { public ushort Cap, ConType; public IntPtr hContainer; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_FIX32 { public short Whole; public ushort Frac; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_FRAME { public TW_FIX32 Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_USERINTERFACE { public ushort ShowUI, ModalUI; public IntPtr hParent; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_STATUS { public ushort ConditionCode, Reserved; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_PENDINGXFERS { public ushort Count; public uint Reserved; }

    [StructLayout(LayoutKind.Sequential, Pack = 2, CharSet = CharSet.Ansi)]
    struct TW_SETUPFILEXFER
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 255)] public string FileName;
        public ushort Format;
        public short VRefNum;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct TW_EVENT { public IntPtr pEvent; public ushort TWMessage; }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG
    {
        public IntPtr hWnd;
        public uint Message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint Time;
        public POINT Point;
    }

    [DllImport("twain_32.dll", EntryPoint = "DSM_Entry", CallingConvention = CallingConvention.StdCall)]
    static extern ushort DSM_Entry(ref TW_IDENTITY origin, IntPtr dest, uint dg, ushort dat, ushort msg, IntPtr data);

    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr hWnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);

    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr mem);

    static TW_IDENTITY app;
    static IntPtr ds;

    static string outputPath;
    static int dpi = 600;
    static string colour = "color";
    static string page = "a4";
    static string device;

    [STAThread]
    static int Main(string[] argv)
    {
        try
        {
            // ScanGear writes its UI state files into the current directory; keep
            // them next to the program rather than wherever it was launched from.
            try { Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory); } catch { }

            if (!ParseArgs(argv)) { Usage(); return 1; }

            using (Form host = new Form())
            {
                IntPtr hwnd = host.Handle;
                return Run(hwnd);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    static void Usage()
    {
        Console.Error.WriteLine("usage: TwainScan.exe --output <file.png> [--dpi N] [--color color|gray|bw] [--page a4|letter|a5|full] [--device name]");
    }

    static bool ParseArgs(string[] argv)
    {
        for (int i = 0; i < argv.Length; i++)
        {
            string key = argv[i];
            string value = i + 1 < argv.Length ? argv[i + 1] : null;
            switch (key)
            {
                case "--output": if (value == null) return false; outputPath = value; i++; break;
                case "--dpi": if (value == null) return false; int.TryParse(value, out dpi); i++; break;
                case "--color": if (value == null) return false; colour = value; i++; break;
                case "--page": if (value == null) return false; page = value; i++; break;
                case "--device": if (value == null) return false; device = value; i++; break;
                default: return false;
            }
        }
        if (string.IsNullOrEmpty(outputPath)) return false;
        if (dpi < 75 || dpi > 4800) return false;
        return true;
    }

    static string Status()
    {
        IntPtr mem = Marshal.AllocHGlobal(4);
        try
        {
            ushort rc = DSM_Entry(ref app, ds, DG_CONTROL, DAT_STATUS, MSG_GET, mem);
            if (rc != 0) return "status rc=" + rc;
            TW_STATUS st = (TW_STATUS)Marshal.PtrToStructure(mem, typeof(TW_STATUS));
            return "condition=" + st.ConditionCode;
        }
        finally { Marshal.FreeHGlobal(mem); }
    }

    static void Fail(string what, ushort rc)
    {
        Console.Error.WriteLine(what + " failed (rc=" + rc + ", " + Status() + ")");
    }

    static IntPtr OneValue(ushort type, byte[] value)
    {
        IntPtr mem = GlobalAlloc(0x0042, (UIntPtr)(2 + value.Length));
        IntPtr p = GlobalLock(mem);
        Marshal.WriteInt16(p, 0, (short)type);
        Marshal.Copy(value, 0, (IntPtr)((long)p + 2), value.Length);
        GlobalUnlock(mem);
        return mem;
    }

    static byte[] U16(ushort v) { return BitConverter.GetBytes(v); }

    static byte[] Fix32(double v)
    {
        short whole = (short)Math.Floor(v);
        ushort frac = (ushort)Math.Round((v - whole) * 65536.0);
        byte[] b = new byte[4];
        Buffer.BlockCopy(BitConverter.GetBytes(whole), 0, b, 0, 2);
        Buffer.BlockCopy(BitConverter.GetBytes(frac), 0, b, 2, 2);
        return b;
    }

    static byte[] Frame(double left, double top, double right, double bottom)
    {
        byte[] o = new byte[16];
        Buffer.BlockCopy(Fix32(left), 0, o, 0, 4);
        Buffer.BlockCopy(Fix32(top), 0, o, 4, 4);
        Buffer.BlockCopy(Fix32(right), 0, o, 8, 4);
        Buffer.BlockCopy(Fix32(bottom), 0, o, 12, 4);
        return o;
    }

    static ushort SetCap(ushort cap, ushort type, byte[] value)
    {
        IntPtr container = OneValue(type, value);
        TW_CAPABILITY c = new TW_CAPABILITY();
        c.Cap = cap; c.ConType = TWON_ONEVALUE; c.hContainer = container;
        IntPtr mem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_CAPABILITY)));
        try
        {
            Marshal.StructureToPtr(c, mem, false);
            return DSM_Entry(ref app, ds, DG_CONTROL, DAT_CAPABILITY, MSG_SET, mem);
        }
        finally
        {
            GlobalFree(container);
            Marshal.FreeHGlobal(mem);
        }
    }

    static bool PumpUntilReady(int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            MSG msg;
            if (!PeekMessage(out msg, IntPtr.Zero, 0, 0, 1)) { Thread.Sleep(15); continue; }

            IntPtr msgMem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(MSG)));
            Marshal.StructureToPtr(msg, msgMem, false);
            TW_EVENT ev = new TW_EVENT();
            ev.pEvent = msgMem;
            IntPtr evMem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_EVENT)));
            Marshal.StructureToPtr(ev, evMem, false);

            ushort rc = DSM_Entry(ref app, ds, DG_CONTROL, DAT_EVENT, MSG_PROCESSEVENT, evMem);
            ev = (TW_EVENT)Marshal.PtrToStructure(evMem, typeof(TW_EVENT));
            Marshal.FreeHGlobal(evMem);
            Marshal.FreeHGlobal(msgMem);

            if (rc == TWRC_DSEVENT)
            {
                if (ev.TWMessage == MSG_XFERREADY) return true;
            }
            else if (rc == TWRC_NOTDSEVENT)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        return false;
    }

    static int Run(IntPtr hwnd)
    {
        app = new TW_IDENTITY();
        app.Version.MajorNum = 1;
        app.Version.Info = "CanonScan";
        app.ProtocolMajor = 2; app.ProtocolMinor = 4;
        app.SupportedGroups = DG_IMAGE | DG_CONTROL;
        app.Manufacturer = "CanonScan";
        app.ProductFamily = "CanonScan";
        app.ProductName = "CanonScan";

        IntPtr hwndBox = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(hwndBox, hwnd);

        if (DSM_Entry(ref app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_OPENDSM, hwndBox) != 0)
        {
            Console.Error.WriteLine("Could not open the TWAIN data source manager.");
            return 2;
        }

        try
        {
            // Find the data source.
            string chosenName = null;
            TW_IDENTITY chosen = new TW_IDENTITY();
            IntPtr ident = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_IDENTITY)));
            try
            {
                TW_IDENTITY probe = new TW_IDENTITY();
                probe.Version.MajorNum = 1;
                Marshal.StructureToPtr(probe, ident, false);
                ushort r = DSM_Entry(ref app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_GETFIRST, ident);
                while (r == 0)
                {
                    TW_IDENTITY id = (TW_IDENTITY)Marshal.PtrToStructure(ident, typeof(TW_IDENTITY));
                    bool match = device == null
                        ? id.ProductName != null && id.ProductName.IndexOf("CanoScan", StringComparison.OrdinalIgnoreCase) >= 0
                        : string.Equals(id.ProductName, device, StringComparison.OrdinalIgnoreCase);
                    if (chosenName == null && match) { chosenName = id.ProductName; chosen = id; }
                    r = DSM_Entry(ref app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_GETNEXT, ident);
                }
            }
            finally { Marshal.FreeHGlobal(ident); }

            if (chosenName == null)
            {
                Console.Error.WriteLine("No Canon TWAIN data source found. Is Canon ScanGear installed?");
                return 2;
            }

            IntPtr dsIdent = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_IDENTITY)));
            Marshal.StructureToPtr(chosen, dsIdent, false);
            if (DSM_Entry(ref app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_OPENDS, dsIdent) != 0)
            {
                Console.Error.WriteLine("The scanner could not be opened (another program may be using it).");
                return 3;
            }
            ds = dsIdent;

            try
            {
                Console.WriteLine("source: " + chosenName);

                SetCap(ICAP_UNITS, TWTY_UINT16, U16(0));  // inches
                SetCap(ICAP_PIXELTYPE, TWTY_UINT16,
                    U16(colour == "bw" ? TWPT_BW : (colour == "gray" ? TWPT_GRAY : TWPT_RGB)));
                SetCap(ICAP_XRESOLUTION, TWTY_FIX32, Fix32(dpi));
                SetCap(ICAP_YRESOLUTION, TWTY_FIX32, Fix32(dpi));

                double w, h;
                PageInches(page, out w, out h);
                if (page != "full") SetCap(ICAP_FRAMES, TWTY_FRAME, Frame(0, 0, w, h));

                if (SetCap(ICAP_XFERMECH, TWTY_UINT16, U16(TWSX_FILE)) != 0 ||
                    SetCap(ICAP_IMAGEFILEFORMAT, TWTY_UINT16, U16(TWFF_PNG)) != 0)
                {
                    Console.Error.WriteLine("The scanner refused PNG file transfer.");
                    return 4;
                }

                if (File.Exists(outputPath)) File.Delete(outputPath);
                TW_SETUPFILEXFER sfx = new TW_SETUPFILEXFER();
                sfx.FileName = outputPath;
                sfx.Format = 2; // TWFF_BMP; the actual output format comes from ICAP_IMAGEFILEFORMAT
                sfx.VRefNum = 0;
                IntPtr sfxMem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_SETUPFILEXFER)));
                Marshal.StructureToPtr(sfx, sfxMem, false);
                ushort rc = DSM_Entry(ref app, ds, DG_CONTROL, DAT_SETUPFILEXFER, MSG_SET, sfxMem);
                Marshal.FreeHGlobal(sfxMem);
                if (rc != 0) { Fail("SETUPFILEXFER", rc); return 4; }

                TW_USERINTERFACE ui = new TW_USERINTERFACE();
                ui.ShowUI = 0; ui.ModalUI = 0; ui.hParent = hwnd;
                IntPtr uiMem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_USERINTERFACE)));
                Marshal.StructureToPtr(ui, uiMem, false);
                rc = DSM_Entry(ref app, ds, DG_CONTROL, DAT_USERINTERFACE, MSG_ENABLEDS, uiMem);
                Marshal.FreeHGlobal(uiMem);
                if (rc != 0) { Fail("ENABLEDS", rc); return 5; }

                if (!PumpUntilReady(120000))
                {
                    Console.Error.WriteLine("The scanner never became ready (is the lid open or the device busy?).");
                    return 5;
                }

                rc = DSM_Entry(ref app, ds, DG_IMAGE, DAT_IMAGEFILEXFER, MSG_GET, IntPtr.Zero);
                if (rc != 0 && rc != 6) { Fail("IMAGEFILEXFER", rc); return 6; }

                IntPtr pend = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TW_PENDINGXFERS)));
                DSM_Entry(ref app, ds, DG_CONTROL, DAT_PENDINGXFERS, MSG_ENDXFER, pend);
                Marshal.FreeHGlobal(pend);

                if (!File.Exists(outputPath)) { Console.Error.WriteLine("The scanner reported success but wrote no file."); return 7; }
                long size = new FileInfo(outputPath).Length;
                if (size == 0) { Console.Error.WriteLine("The scanner wrote an empty file."); return 7; }

                Console.WriteLine("image written: " + size + " bytes");
                return 0;
            }
            finally
            {
                DSM_Entry(ref app, ds, DG_CONTROL, DAT_USERINTERFACE, MSG_DISABLEDS, IntPtr.Zero);
                DSM_Entry(ref app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_CLOSEDS, ds);
                Marshal.FreeHGlobal(dsIdent);
            }
        }
        finally
        {
            DSM_Entry(ref app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_CLOSEDSM, hwndBox);
            Marshal.FreeHGlobal(hwndBox);
        }
    }

    static void PageInches(string id, out double width, out double height)
    {
        switch (id)
        {
            case "letter": width = 8.5; height = 11.0; break;
            case "a5": width = 5.83; height = 8.27; break;
            case "full": width = 8.5; height = 11.69; break;
            default: width = 8.27; height = 11.69; break;
        }
    }
}
