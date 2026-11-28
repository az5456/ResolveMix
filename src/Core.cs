// Core.cs - shared engine: HID access, Speed Editor protocol, key injection, config, bridge.
// Used by SpeedEditorGUI.exe (WinForms).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SpeedEditorKeys
{
    // ------------------------------------------------------------------ native

    static class Native
    {
        public const int DIGCF_PRESENT = 0x02;
        public const int DIGCF_DEVICEINTERFACE = 0x10;
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 1;
        public const uint FILE_SHARE_WRITE = 2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const uint IOCTL_HID_GET_FEATURE = 0x000B0192;
        public const int ERROR_IO_PENDING = 997;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public short VendorID;
            public short ProductID;
            public short VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            public bool bInheritHandle;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr p, uint f);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, uint i, ref SP_DEVICE_INTERFACE_DATA x);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA x, IntPtr b, uint sz, ref uint need, IntPtr d);
        [DllImport("setupapi.dll")]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public int DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        public const int DIGCF_ALLCLASSES = 0x04;

        [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevsByEnumerator(IntPtr g, string enumerator, IntPtr p, uint f);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInfo(IntPtr s, uint i, ref SP_DEVINFO_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInstanceIdW(IntPtr s, ref SP_DEVINFO_DATA d, StringBuilder id, int size, out int need);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDevicePropertyW(IntPtr s, ref SP_DEVINFO_DATA d, ref DEVPROPKEY key, out uint type, byte[] buf, int size, out int need, int flags);

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")]
        public static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        public static extern bool HidD_GetProductString(IntPtr h, StringBuilder b, int l);
        [DllImport("hid.dll")]
        public static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr pp);
        [DllImport("hid.dll")]
        public static extern bool HidD_FreePreparsedData(IntPtr pp);
        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr pp, IntPtr caps);
        [DllImport("hid.dll")]
        public static extern bool HidD_SetFeature(IntPtr h, byte[] b, int l);
        [DllImport("hid.dll")]
        public static extern bool HidD_SetNumInputBuffers(IntPtr h, int n);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string n, uint a, uint s, ref SECURITY_ATTRIBUTES sa, uint d, uint f, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inb, int inl, IntPtr outb, int outl, out int got, ref NativeOverlapped ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr h, IntPtr b, int n, IntPtr got, ref NativeOverlapped ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr h, IntPtr b, int n, IntPtr got, ref NativeOverlapped ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr h, ref NativeOverlapped ov, out int got, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr a, bool m, bool i, IntPtr n);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr h, int ms);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIo(IntPtr h);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint code, uint mapType);
    }

    // ------------------------------------------------------------------ device

    sealed class HidDevice : IDisposable
    {
        public const int BMD_VID = 0x1EDB;
        public const int SPEED_EDITOR_PID = 0xDA0E;

        public IntPtr Handle;
        public int Vid, Pid;
        public int InLen, OutLen, FeatLen;
        public int UsagePage, Usage;
        public string Product = "";
        public string Path = "";
        public bool ReadWrite;

        public bool IsOpen { get { return Handle != IntPtr.Zero && Handle != new IntPtr(-1); } }

        /// <summary>Connected over Bluetooth LE (HID over GATT) rather than USB.</summary>
        public bool Bluetooth
        {
            get { return Path.IndexOf("{00001812-", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        /// <summary>Bluetooth address from a HID-over-GATT path ("..._aabbccddeeff#..."), or null.</summary>
        public string BluetoothAddress
        {
            get
            {
                if (!Bluetooth) return null;
                int hash = Path.IndexOf('#', Path.IndexOf('}') + 1);
                if (hash < 13 || Path[hash - 13] != '_') return null;
                string mac = Path.Substring(hash - 12, 12);
                foreach (char c in mac)
                    if (!Uri.IsHexDigit(c)) return null;
                return mac.ToUpperInvariant();
            }
        }

        /// <summary>
        /// Battery level Windows keeps for a Bluetooth LE device (Windows reads the
        /// standard Battery Service itself): DEVPKEY_Bluetooth_Battery on the
        /// BTHLE\DEV_[mac] node. Returns -1 when unknown.
        /// </summary>
        public static int BluetoothBattery(string mac)
        {
            if (string.IsNullOrEmpty(mac)) return -1;
            IntPtr set = Native.SetupDiGetClassDevsByEnumerator(IntPtr.Zero, "BTHLE", IntPtr.Zero,
                Native.DIGCF_ALLCLASSES | Native.DIGCF_PRESENT);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return -1;
            try
            {
                string want = "BTHLE\\DEV_" + mac + "\\";
                var info = new Native.SP_DEVINFO_DATA();
                info.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                var id = new StringBuilder(512);
                for (uint i = 0; Native.SetupDiEnumDeviceInfo(set, i, ref info); i++)
                {
                    int need;
                    if (!Native.SetupDiGetDeviceInstanceIdW(set, ref info, id, id.Capacity, out need)) continue;
                    if (!id.ToString().StartsWith(want, StringComparison.OrdinalIgnoreCase)) continue;

                    var key = new Native.DEVPROPKEY();
                    key.fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5");
                    key.pid = 2;
                    uint type;
                    byte[] buf = new byte[4];
                    if (Native.SetupDiGetDevicePropertyW(set, ref info, ref key, out type, buf, buf.Length, out need, 0)
                        && need >= 1 && buf[0] <= 100)
                        return buf[0];
                    return -1;
                }
                return -1;
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
        }

        static HidDevice TryOpen(string path)
        {
            var sa = new Native.SECURITY_ATTRIBUTES();
            sa.nLength = Marshal.SizeOf(typeof(Native.SECURITY_ATTRIBUTES));

            IntPtr h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, ref sa, Native.OPEN_EXISTING,
                Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            bool rw = h != new IntPtr(-1);
            if (!rw)
            {
                h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                    ref sa, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            }
            if (h == new IntPtr(-1)) return null;

            var d = new HidDevice();
            d.Handle = h;
            d.ReadWrite = rw;
            d.Path = path;
            Native.HidD_SetNumInputBuffers(h, 64);

            var att = new Native.HIDD_ATTRIBUTES();
            att.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
            if (Native.HidD_GetAttributes(h, ref att))
            {
                d.Vid = att.VendorID & 0xFFFF;
                d.Pid = att.ProductID & 0xFFFF;
            }
            var sb = new StringBuilder(256);
            Native.HidD_GetProductString(h, sb, 512);
            d.Product = sb.ToString();
            // The Bluetooth interface reports no product string.
            if (d.Product.Length == 0 && d.Vid == BMD_VID && d.Pid == SPEED_EDITOR_PID)
                d.Product = "DaVinci Resolve Speed Editor";

            IntPtr pp;
            if (Native.HidD_GetPreparsedData(h, out pp))
            {
                IntPtr caps = Marshal.AllocHGlobal(256);
                try
                {
                    if (Native.HidP_GetCaps(pp, caps) == 0x00110000)
                    {
                        d.Usage = Marshal.ReadInt16(caps, 0) & 0xFFFF;
                        d.UsagePage = Marshal.ReadInt16(caps, 2) & 0xFFFF;
                        d.InLen = Marshal.ReadInt16(caps, 4);
                        d.OutLen = Marshal.ReadInt16(caps, 6);
                        d.FeatLen = Marshal.ReadInt16(caps, 8);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(caps);
                    Native.HidD_FreePreparsedData(pp);
                }
            }
            return d;
        }

        public static List<HidDevice> Enumerate()
        {
            var result = new List<HidDevice>();
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero,
                Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;

            var did = new Native.SP_DEVICE_INTERFACE_DATA();
            did.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
            for (uint i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
            {
                uint need = 0;
                Native.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, ref need, IntPtr.Zero);
                if (need == 0) continue;
                IntPtr buf = Marshal.AllocHGlobal((int)need);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref did, buf, need, ref need, IntPtr.Zero)) continue;
                    string path = FindPath(buf, (int)need);
                    if (path == null) continue;
                    HidDevice d = TryOpen(path);
                    if (d == null) continue;
                    if (d.Vid != BMD_VID) { d.Dispose(); continue; }
                    result.Add(d);
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            Native.SetupDiDestroyDeviceInfoList(set);
            return result;
        }

        static string FindPath(IntPtr buf, int size)
        {
            for (int off = 0; off + 6 < size; off += 2)
            {
                if (Marshal.ReadByte(buf, off) == 0x5C && Marshal.ReadByte(buf, off + 1) == 0x00 &&
                    Marshal.ReadByte(buf, off + 2) == 0x5C && Marshal.ReadByte(buf, off + 3) == 0x00 &&
                    Marshal.ReadByte(buf, off + 4) == 0x3F && Marshal.ReadByte(buf, off + 5) == 0x00)
                    return Marshal.PtrToStringUni(IntPtr.Add(buf, off));
            }
            return null;
        }

        public static HidDevice OpenSpeedEditor()
        {
            List<HidDevice> all = Enumerate();
            HidDevice best = null;
            foreach (HidDevice d in all)
            {
                bool candidate = d.FeatLen >= 10 && (d.Pid == SPEED_EDITOR_PID || d.UsagePage == 0xFF00);
                if (candidate && best == null) best = d;
                else d.Dispose();
            }
            return best;
        }

        // ---------------------------------------------------------- reports

        public bool SetFeature(byte[] data)
        {
            int len = FeatLen > 0 ? FeatLen : data.Length;
            byte[] buf = new byte[len];
            Array.Copy(data, buf, Math.Min(data.Length, buf.Length));
            bool ok = Native.HidD_SetFeature(Handle, buf, buf.Length);
            if (!ok) Log.Debug("  SetFeature failed, error " + Marshal.GetLastWin32Error());
            return ok;
        }

        const int IO_READ = 0, IO_WRITE = 1, IO_GET_FEATURE = 2;
        const int IO_TIMEOUT = -2;

        /// <summary>
        /// One overlapped call on a pinned buffer. The buffer must stay pinned until the
        /// kernel is done with it: an unpinned byte[] can be moved by the GC while the
        /// read is still pending. Returns bytes transferred, IO_TIMEOUT, or -1 on error.
        /// </summary>
        int Io(int kind, byte[] buf, int timeoutMs)
        {
            GCHandle pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
            IntPtr ev = Native.CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
            try
            {
                IntPtr ptr = pin.AddrOfPinnedObject();
                var ov = new NativeOverlapped();
                ov.EventHandle = ev;
                int got = 0;
                bool ok;
                if (kind == IO_READ) ok = Native.ReadFile(Handle, ptr, buf.Length, IntPtr.Zero, ref ov);
                else if (kind == IO_WRITE) ok = Native.WriteFile(Handle, ptr, buf.Length, IntPtr.Zero, ref ov);
                // Same buffer as input and output, same length - see HANDOFF.md.
                else ok = Native.DeviceIoControl(Handle, Native.IOCTL_HID_GET_FEATURE, ptr, buf.Length, ptr, buf.Length, out got, ref ov);

                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != Native.ERROR_IO_PENDING) { LastWin32Error = err; return -1; }
                }
                if (Native.WaitForSingleObject(ev, timeoutMs) != 0)
                {
                    Native.CancelIo(Handle);
                    // The cancel can race a completion; wait either way so the buffer stays
                    // pinned until the request is really finished, and keep any data it got.
                    Native.WaitForSingleObject(ev, 2000);
                    if (Native.GetOverlappedResult(Handle, ref ov, out got, false) && got > 0) return got;
                    return IO_TIMEOUT;
                }
                if (!Native.GetOverlappedResult(Handle, ref ov, out got, false))
                {
                    LastWin32Error = Marshal.GetLastWin32Error();
                    return -1;
                }
                return got;
            }
            finally
            {
                Native.CloseHandle(ev);
                pin.Free();
            }
        }

        public int LastWin32Error;

        public byte[] GetFeature(byte reportId, int len)
        {
            byte[] buf = new byte[len];
            buf[0] = reportId;
            int n = Io(IO_GET_FEATURE, buf, 1000);
            if (n < 0)
            {
                Log.Debug("  GetFeature(" + reportId + ") failed, " + (n == IO_TIMEOUT ? "timeout" : "error " + LastWin32Error));
                return null;
            }
            return buf;
        }

        public bool Write(byte[] data)
        {
            int len = OutLen > 0 ? OutLen : data.Length;
            byte[] buf = new byte[len];
            Array.Copy(data, buf, Math.Min(data.Length, buf.Length));
            int n = Io(IO_WRITE, buf, 1000);
            if (n < 0) Log.Debug("  Write failed, " + (n == IO_TIMEOUT ? "timeout" : "error " + LastWin32Error));
            return n >= 0;
        }

        /// <summary>Bytes read, 0 on timeout, -1 if the device is gone.</summary>
        public int Read(byte[] buf, int timeoutMs)
        {
            int n = Io(IO_READ, buf, timeoutMs);
            return n == IO_TIMEOUT ? 0 : n;
        }

        // ---------------------------------------------------------- protocol

        static ulong Rotl8(ulong v)
        {
            return (v << 56) | (v >> 8);
        }

        static ulong AuthResponse(ulong challenge)
        {
            ulong[] even =
            {
                0x3ae1206f97c10bc8UL, 0x2a9ab32bebf244c6UL, 0x20a6f8b8df9adf0aUL, 0xaf80ece52cfc1719UL,
                0xec2ee2f7414fd151UL, 0xb055adfd73344a15UL, 0xa63d2e3059001187UL, 0x751bf623f42e0ddeUL
            };
            ulong[] odd =
            {
                0x3e22b34f502e7fdeUL, 0x24656b981875ab1cUL, 0xa17f3456df7bf8c3UL, 0x6df72e1941aef698UL,
                0x72226f011e66ab94UL, 0x3831a3c606296b42UL, 0xfd7ff81881332c89UL, 0x61a3f6474ff236c6UL
            };
            const ulong mask = 0xa79a63f585d37bf0UL;
            int n = (int)(challenge & 7);
            ulong v = challenge;
            for (int i = 0; i < n; i++) v = Rotl8(v);
            ulong k;
            if ((v & 1) == ((0x78UL >> n) & 1)) k = even[n];
            else { v ^= Rotl8(v); k = odd[n]; }
            return v ^ (Rotl8(v) & mask) ^ k;
        }

        /// <summary>Why the last Authenticate() failed.</summary>
        public string AuthError = "";

        public bool Authenticate()
        {
            AuthError = "";
            byte[] challenge = null;
            for (int attempt = 0; attempt < 3 && challenge == null; attempt++)
            {
                SetFeature(new byte[] { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
                challenge = GetFeature(6, 10);
                if (challenge != null && !(challenge[0] == 6 && challenge[1] == 0)) challenge = null;
                if (challenge == null) Thread.Sleep(50);
            }
            if (challenge == null)
            {
                AuthError = "authentication failed: no challenge from device";
                return false;
            }

            SetFeature(new byte[] { 6, 1, 0, 0, 0, 0, 0, 0, 0, 0 });
            byte[] theirResponse = GetFeature(6, 10);
            if (theirResponse == null || theirResponse[0] != 6 || theirResponse[1] != 2)
            {
                AuthError = "authentication failed at step 2";
                return false;
            }

            ulong response = AuthResponse(BitConverter.ToUInt64(challenge, 2));
            byte[] packet = new byte[10];
            packet[0] = 6;
            packet[1] = 3;
            Array.Copy(BitConverter.GetBytes(response), 0, packet, 2, 8);
            SetFeature(packet);

            byte[] status = GetFeature(6, 10);
            if (status == null || status[0] != 6 || status[1] != 4)
            {
                AuthError = "authentication failed at step 4";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Battery state from feature report 7: {07, charging, percent}. The device only
        /// sends input report 7 when the level changes, so poll this instead. The read
        /// must ask for exactly 3 bytes; the full 33-byte feature length fails.
        /// </summary>
        public bool ReadBattery(out bool charging, out int level)
        {
            charging = false;
            level = -1;
            if (Bluetooth)
            {
                // Feature report 7 is not served over Bluetooth (error 87 at any length).
                // Off the cable it runs on its battery, so it is not charging.
                level = BluetoothBattery(BluetoothAddress);
                return level >= 0;
            }
            byte[] r = GetFeature(7, 3);
            if (r == null || r[0] != 7 || r[2] > 100) return false;
            charging = r[1] != 0;
            level = r[2];
            return true;
        }

        public void SetLeds(uint bits)
        {
            Write(new byte[] { 2,
                (byte)(bits & 0xFF), (byte)((bits >> 8) & 0xFF),
                (byte)((bits >> 16) & 0xFF), (byte)((bits >> 24) & 0xFF) });
        }

        public void SetJogLeds(byte bits)
        {
            Write(new byte[] { 4, bits });
        }

        /// <summary>
        /// Wheel report mode (input report 3 carries an int32). Measured on hardware:
        /// 0 and 2 report the wheel's signed angular velocity (about 31,700 = one turn
        /// per second), sent only when it changes; 1 reports a position clamped to
        /// 0..4096 (shuttle-like). The bridge uses 2.
        /// </summary>
        public void SetJogMode(byte mode)
        {
            // The trailing 0xFF matters: with 0x00 the device keeps reporting in its
            // default mode and resets the position reference differently.
            Write(new byte[] { 3, mode, 0, 0, 0, 0, 0xFF });
        }

        public void Dispose()
        {
            if (IsOpen)
            {
                Native.CloseHandle(Handle);
                Handle = IntPtr.Zero;
            }
        }
    }

    // ------------------------------------------------------------------ buttons

    struct ButtonDef
    {
        public int Code;
        public string Name;
        public int LedBit;

        public ButtonDef(int code, string name, int ledBit)
        {
            Code = code; Name = name; LedBit = ledBit;
        }
    }

    static class Buttons
    {
        public static readonly ButtonDef[] All =
        {
            new ButtonDef(0x01, "SMART_INSERT", -1),
            new ButtonDef(0x02, "APPEND", -1),
            new ButtonDef(0x03, "RIPPLE_OVERWRITE", -1),
            new ButtonDef(0x04, "CLOSE_UP", 0),
            new ButtonDef(0x05, "PLACE_ON_TOP", -1),
            new ButtonDef(0x06, "SOURCE_OVERWRITE", -1),
            new ButtonDef(0x07, "IN", -1),
            new ButtonDef(0x08, "OUT", -1),
            new ButtonDef(0x09, "TRIM_IN", -1),
            new ButtonDef(0x0A, "TRIM_OUT", -1),
            new ButtonDef(0x0B, "ROLL", -1),
            new ButtonDef(0x0C, "SLIP_SOURCE", -1),
            new ButtonDef(0x0D, "SLIP_DEST", -1),
            new ButtonDef(0x0E, "TRANSITION_DURATION", -1),
            new ButtonDef(0x0F, "CUT", 1),
            new ButtonDef(0x10, "DISSOLVE", 2),
            new ButtonDef(0x11, "SMOOTH_CUT", 3),
            new ButtonDef(0x1A, "SOURCE", -1),
            new ButtonDef(0x1B, "TIMELINE", -1),
            new ButtonDef(0x1C, "SHUTTLE", -1),
            new ButtonDef(0x1D, "JOG", -1),
            new ButtonDef(0x1E, "SCROLL", -1),
            new ButtonDef(0x1F, "SYNC_BIN", -1),
            new ButtonDef(0x22, "TRANSITION", 4),
            new ButtonDef(0x25, "VIDEO_ONLY", 13),
            new ButtonDef(0x26, "AUDIO_ONLY", 17),
            new ButtonDef(0x2B, "RIPPLE_DELETE", -1),
            new ButtonDef(0x2C, "AUDIO_LEVEL", -1),
            new ButtonDef(0x2D, "FULL_VIEW", -1),
            new ButtonDef(0x2E, "SNAP", 5),
            new ButtonDef(0x2F, "SPLIT", -1),
            new ButtonDef(0x30, "LIVE_OVERWRITE", 9),
            new ButtonDef(0x31, "ESC", -1),
            new ButtonDef(0x33, "CAM1", 14),
            new ButtonDef(0x34, "CAM2", 15),
            new ButtonDef(0x35, "CAM3", 16),
            new ButtonDef(0x36, "CAM4", 10),
            new ButtonDef(0x37, "CAM5", 11),
            new ButtonDef(0x38, "CAM6", 12),
            new ButtonDef(0x39, "CAM7", 6),
            new ButtonDef(0x3A, "CAM8", 7),
            new ButtonDef(0x3B, "CAM9", 8),
            new ButtonDef(0x3C, "STOP_PLAY", -1)
        };

        static Dictionary<string, int> _byName;
        static Dictionary<int, ButtonDef> _byCode;

        static string Norm(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s.ToUpperInvariant())
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        public static void Init()
        {
            if (_byName != null) return;
            _byName = new Dictionary<string, int>(StringComparer.Ordinal);
            _byCode = new Dictionary<int, ButtonDef>();
            foreach (ButtonDef b in All)
            {
                _byCode[b.Code] = b;
                _byName[Norm(b.Name)] = b.Code;
            }
            Alias("SMARTINSRT", 0x01); Alias("SMARTINS", 0x01);
            Alias("APPND", 0x02);
            Alias("RIPLOWR", 0x03); Alias("RIPPLEOWR", 0x03);
            Alias("CLOSEUP", 0x04);
            Alias("PLACEONTOP", 0x05);
            Alias("SRCOWR", 0x06); Alias("SOURCEOWR", 0x06);
            Alias("TRANSDUR", 0x0E); Alias("TRANSITIONDUR", 0x0E);
            Alias("SMTHCUT", 0x11);
            Alias("SHTL", 0x1C);
            Alias("SCRL", 0x1E);
            Alias("SYNCBIN", 0x1F);
            Alias("AUDIOLEVEL", 0x2C);
            Alias("FULLVIEW", 0x2D);
            Alias("TRANS", 0x22);
            Alias("RIPLDEL", 0x2B); Alias("RIPPLEDELETE", 0x2B);
            Alias("LIVEOVR", 0x30); Alias("LIVEOWR", 0x30);
            Alias("VIDEOONLY", 0x25);
            Alias("AUDIOONLY", 0x26);
            Alias("STOPPLAY", 0x3C); Alias("PLAY", 0x3C);
        }

        static void Alias(string name, int code)
        {
            _byName[Norm(name)] = code;
        }

        public static bool TryGetCode(string name, out int code)
        {
            return _byName.TryGetValue(Norm(name), out code);
        }

        public static ButtonDef Get(int code)
        {
            ButtonDef d;
            if (_byCode.TryGetValue(code, out d)) return d;
            return new ButtonDef(code, string.Format("0x{0:X2}", code), -1);
        }
    }

    // ------------------------------------------------------------------ keys

    static class Keys
    {
        const uint INPUT_KEYBOARD = 1;
        const uint INPUT_MOUSE = 0;
        const uint KEYEVENTF_KEYUP = 0x0002;
        const uint MOUSEEVENTF_WHEEL = 0x0800;
        const uint MOUSEEVENTF_HWHEEL = 0x1000;

        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_SHIFT = 0x10;
        public const int VK_LWIN = 0x5B;

        const uint KEYEVENTF_EXTENDEDKEY = 0x0001;

        static readonly Dictionary<string, int> Names = new Dictionary<string, int>(StringComparer.Ordinal);
        // First name registered for a code wins, so ENTER beats RETURN, DELETE beats DEL.
        static readonly Dictionary<int, string> CanonicalNames = new Dictionary<int, string>();
        // How many held chords currently want each key down. Two buttons that both use
        // CTRL keep it down until the last of them is released.
        static readonly Dictionary<int, int> DownCount = new Dictionary<int, int>();
        static readonly object Gate = new object();

        static Keys()
        {
            for (int i = 0; i < 26; i++) Names[((char)('A' + i)).ToString()] = 0x41 + i;
            for (int i = 0; i < 10; i++) Names[i.ToString()] = 0x30 + i;
            for (int i = 1; i <= 24; i++) Names["F" + i] = 0x6F + i;

            Names["SPACE"] = 0x20;
            Names["ENTER"] = 0x0D;
            Names["RETURN"] = 0x0D;
            Names["TAB"] = 0x09;
            Names["ESC"] = 0x1B;
            Names["ESCAPE"] = 0x1B;
            Names["BACKSPACE"] = 0x08;
            Names["DELETE"] = 0x2E;
            Names["DEL"] = 0x2E;
            Names["INSERT"] = 0x2D;
            Names["HOME"] = 0x24;
            Names["END"] = 0x23;
            Names["PAGEUP"] = 0x21;
            Names["PAGEDOWN"] = 0x22;
            Names["LEFT"] = 0x25;
            Names["UP"] = 0x26;
            Names["RIGHT"] = 0x27;
            Names["DOWN"] = 0x28;
            Names["CAPSLOCK"] = 0x14;
            Names["NUMLOCK"] = 0x90;
            Names["SCROLLLOCK"] = 0x91;
            Names["PRINTSCREEN"] = 0x2C;
            Names["PAUSE"] = 0x13;
            Names["APPLICATIONS"] = 0x5D;
            Names["MEDIA_PLAY_PAUSE"] = 0xB3;
            Names["MEDIA_NEXT"] = 0xB0;
            Names["MEDIA_PREV"] = 0xB1;
            Names["MEDIA_STOP"] = 0xB2;
            Names["VOLUME_UP"] = 0xAF;
            Names["VOLUME_DOWN"] = 0xAE;
            Names["VOLUME_MUTE"] = 0xAD;

            Names["SEMICOLON"] = 0xBA;
            Names["EQUALS"] = 0xBB;
            Names["COMMA"] = 0xBC;
            Names["MINUS"] = 0xBD;
            Names["PERIOD"] = 0xBE;
            Names["SLASH"] = 0xBF;
            Names["BACKTICK"] = 0xC0;
            Names["GRAVE"] = 0xC0;
            Names["LBRACKET"] = 0xDB;
            Names["BACKSLASH"] = 0xDC;
            Names["RBRACKET"] = 0xDD;
            Names["QUOTE"] = 0xDE;
            Names["PLUS"] = 0xBB;
            Names["NUM0"] = 0x60;
            Names["NUM1"] = 0x61;
            Names["NUM2"] = 0x62;
            Names["NUM3"] = 0x63;
            Names["NUM4"] = 0x64;
            Names["NUM5"] = 0x65;
            Names["NUM6"] = 0x66;
            Names["NUM7"] = 0x67;
            Names["NUM8"] = 0x68;
            Names["NUM9"] = 0x69;
            Names["MULTIPLY"] = 0x6A;
            Names["ADD"] = 0x6B;
            Names["SUBTRACT"] = 0x6D;
            Names["DECIMAL"] = 0x6E;
            Names["DIVIDE"] = 0x6F;
            Names["BROWSER_BACK"] = 0xA6;
            Names["BROWSER_FORWARD"] = 0xA7;

            foreach (KeyValuePair<string, int> kv in Names)
                if (!CanonicalNames.ContainsKey(kv.Value)) CanonicalNames[kv.Value] = kv.Key;
        }

        /// <summary>
        /// Every key code must survive Format -> ParseChord, or a key captured in the GUI
        /// would be lost the next time the config is loaded. Returns the number of failures.
        /// </summary>
        public static int RoundTripFailures()
        {
            int bad = 0;
            for (int vk = 1; vk < 0xFF; vk++)
            {
                int[] chord = { VK_CONTROL, vk };
                string text = Format(chord);
                try
                {
                    if (Format(ParseChord(text)) != text) bad++;
                }
                catch (FormatException)
                {
                    bad++;
                }
            }
            return bad;
        }

        public static bool IsModifier(int vk)
        {
            return vk == VK_CONTROL || vk == VK_MENU || vk == VK_SHIFT || vk == VK_LWIN;
        }

        public static int[] ParseChord(string text)
        {
            string[] parts = text.Split('+');
            var vks = new List<int>();
            int main = -1;
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i].Trim().ToUpperInvariant();
                if (token.Length == 0) continue;
                int vk;
                if (token == "CTRL" || token == "CONTROL") vk = VK_CONTROL;
                else if (token == "ALT") vk = VK_MENU;
                else if (token == "SHIFT") vk = VK_SHIFT;
                else if (token == "WIN" || token == "WINDOWS" || token == "META") vk = VK_LWIN;
                else if (!Names.TryGetValue(token, out vk))
                {
                    if (token.StartsWith("0X") && token.Length > 2 &&
                        int.TryParse(token.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out vk) &&
                        vk > 0 && vk < 0xFF)
                    {
                        // raw virtual-key code, written by Format for keys without a name
                    }
                    else if (token.Length == 1)
                    {
                        char c = token[0];
                        if (c >= 'A' && c <= 'Z') vk = 0x41 + (c - 'A');
                        else if (c >= '0' && c <= '9') vk = 0x30 + (c - '0');
                        else throw new FormatException("unknown key '" + token + "'");
                    }
                    else throw new FormatException("unknown key '" + token + "'");
                }
                if (i == parts.Length - 1) main = vk;
                else vks.Add(vk);
            }
            if (main < 0) throw new FormatException("no key in '" + text + "'");
            vks.Add(main);
            return vks.ToArray();
        }

        public static string Format(int[] chord)
        {
            var parts = new List<string>();
            foreach (int vk in chord)
            {
                if (vk == VK_CONTROL) parts.Add("CTRL");
                else if (vk == VK_MENU) parts.Add("ALT");
                else if (vk == VK_SHIFT) parts.Add("SHIFT");
                else if (vk == VK_LWIN) parts.Add("WIN");
                else parts.Add(VkName(vk));
            }
            return string.Join("+", parts.ToArray());
        }

        /// <summary>Name for a virtual key that ParseChord reads back; unknown keys become 0xNN.</summary>
        public static string VkName(int vk)
        {
            string name;
            if (CanonicalNames.TryGetValue(vk, out name)) return name;
            return string.Format("0x{0:X2}", vk);
        }

        /// <summary>Press a key, unless another held chord already holds it.</summary>
        public static void Down(int vk)
        {
            bool send;
            lock (Gate)
            {
                int n;
                DownCount.TryGetValue(vk, out n);
                DownCount[vk] = n + 1;
                send = n == 0;
            }
            if (send) Send(vk, false);
        }

        /// <summary>Release a key once no held chord needs it any more.</summary>
        public static void Up(int vk)
        {
            bool send;
            lock (Gate)
            {
                int n;
                DownCount.TryGetValue(vk, out n);
                if (n <= 1) DownCount.Remove(vk);
                else DownCount[vk] = n - 1;
                send = n <= 1;
            }
            if (send) Send(vk, true);
        }

        public static void Tap(int vk) { Down(vk); Up(vk); }

        /// <summary>Another key-down for a key that is already held (keyboard auto-repeat).</summary>
        public static void Repeat(int vk) { Send(vk, false); }

        public static void ChordDown(int[] chord)
        {
            for (int i = 0; i < chord.Length; i++) Down(chord[i]);
        }

        public static void ChordUp(int[] chord)
        {
            for (int i = chord.Length - 1; i >= 0; i--) Up(chord[i]);
        }

        /// <summary>Vertical mouse wheel in notches; positive scrolls up (away from you).</summary>
        public static void Wheel(int clicks) { MouseWheel(MOUSEEVENTF_WHEEL, 120 * clicks); }

        /// <summary>
        /// Vertical wheel in raw units (120 = one notch). Smaller amounts give smooth,
        /// high-resolution scrolling in apps that support it (browsers, Office, editors).
        /// </summary>
        public static void WheelRaw(int amount) { MouseWheel(MOUSEEVENTF_WHEEL, amount); }

        /// <summary>Horizontal wheel in raw units (120 = one notch); positive scrolls right.</summary>
        public static void HWheelRaw(int amount) { MouseWheel(MOUSEEVENTF_HWHEEL, amount); }

        static void MouseWheel(uint flags, int amount)
        {
            var inputs = new Native.INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].u.mi.dwFlags = flags;
            inputs[0].u.mi.mouseData = (uint)amount;
            Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        static bool IsExtended(int vk)
        {
            // Navigation cluster, arrows, Win keys and media keys use E0-prefixed scan
            // codes; without the flag some apps read them as the numpad variants.
            switch (vk)
            {
                case 0x21: case 0x22: case 0x23: case 0x24:          // PgUp PgDn End Home
                case 0x25: case 0x26: case 0x27: case 0x28:          // arrows
                case 0x2C: case 0x2D: case 0x2E:                     // PrtSc Ins Del
                case 0x5B: case 0x5C: case 0x5D:                     // Win, Apps
                case 0x6F: case 0x90:                                // numpad /, NumLock
                    return true;
            }
            return vk >= 0xA6 && vk <= 0xB7;                         // browser / media / volume
        }

        static void Send(int vk, bool up)
        {
            var inputs = new Native.INPUT[1];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = (ushort)vk;
            // Fill in the scan code too: some apps (Qt, games) look at it instead of the VK.
            inputs[0].u.ki.wScan = (ushort)(Native.MapVirtualKey((uint)vk, 0) & 0xFF);
            uint flags = up ? KEYEVENTF_KEYUP : 0;
            if (IsExtended(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
            inputs[0].u.ki.dwFlags = flags;
            Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }
    }

    // ------------------------------------------------------------------ dial

    /// <summary>
    /// What the jog wheel does. The pad's JOG / SHTL / SCRL buttons pick one of three
    /// modes and each mode has its own action. Positive steps mean "forward": right,
    /// down, next, louder, zoom in.
    /// </summary>
    static class Dial
    {
        public static readonly string[] Modes = { "jog", "shuttle", "scroll" };
        public static readonly string[] ModeLabels = { "JOG", "SHTL", "SCRL" };
        static readonly int[] ModeButtons = { 0x1D, 0x1C, 0x1E };     // JOG, SHUTTLE, SCROLL keys
        static readonly byte[] ModeLamps = { 0x01, 0x02, 0x04 };      // jog lamp bits, report 4

        public static readonly string[] Actions =
        {
            "wheel", "hwheel", "volume", "zoom", "arrows", "updown", "ctrl_arrows", "shift_arrows",
            "undo", "tabs", "alt_tab", "desktops", "media", "none"
        };

        public static readonly string[] ActionLabels =
        {
            "Scroll", "Scroll sideways", "Volume", "Zoom (Ctrl+wheel)", "Left / right arrows",
            "Up / down arrows", "Word jump (Ctrl+arrows)", "Select (Shift+arrows)", "Undo / redo",
            "Browser tabs", "Switch windows (Alt+Tab)", "Virtual desktops", "Previous / next track", "Off"
        };

        public static int ModeIndex(string mode)
        {
            int i = Array.IndexOf(Modes, mode);
            return i < 0 ? 0 : i;
        }

        /// <summary>Mode index for a JOG / SHTL / SCRL button code, -1 for other buttons.</summary>
        public static int ModeOfButton(int code) { return Array.IndexOf(ModeButtons, code); }

        public static byte Lamp(string mode) { return ModeLamps[ModeIndex(mode)]; }

        /// <summary>
        /// How an action responds to the wheel: steps per full turn at 100% speed,
        /// whether it scrolls smoothly (sub-notch wheel amounts) and whether it speeds
        /// up when the wheel is turned fast.
        /// </summary>
        public static void Feel(string action, out double stepsPerTurn, out bool smooth, out bool accelerate)
        {
            smooth = false;
            accelerate = false;
            switch (action)
            {
                case "wheel":
                case "hwheel":
                    stepsPerTurn = 24; smooth = true; accelerate = true; return;
                case "arrows":
                case "updown":
                case "ctrl_arrows":
                case "shift_arrows":
                    stepsPerTurn = 24; accelerate = true; return;
                case "volume": stepsPerTurn = 25; return;      // 2% per step: half the range per turn
                case "undo": stepsPerTurn = 12; return;
                case "zoom": stepsPerTurn = 8; return;
                default: stepsPerTurn = 8; return;             // tabs, windows, desktops, tracks, custom
            }
        }

        public static string Label(string action)
        {
            int i = Array.IndexOf(Actions, action);
            if (i >= 0) return ActionLabels[i];
            int[] left, right;
            if (TryParseCustom(action, out left, out right))
                return "Custom: " + Keys.Format(left) + " / " + Keys.Format(right);
            return action;
        }

        /// <summary>Custom action "LEFT_KEYS, RIGHT_KEYS", e.g. "CTRL+MINUS, CTRL+EQUALS".</summary>
        public static bool TryParseCustom(string action, out int[] left, out int[] right)
        {
            left = null;
            right = null;
            if (action == null) return false;
            int comma = action.IndexOf(',');
            if (comma < 0) return false;
            try
            {
                left = Keys.ParseChord(action.Substring(0, comma));
                right = Keys.ParseChord(action.Substring(comma + 1));
                return true;
            }
            catch (FormatException)
            {
                left = null;
                right = null;
                return false;
            }
        }

        /// <summary>Normalise a config value; unknown values become "none" and are logged.</summary>
        public static string Parse(string value, string mode)
        {
            string v = value.Trim();
            int[] left, right;
            if (TryParseCustom(v, out left, out right)) return Keys.Format(left) + ", " + Keys.Format(right);
            v = v.ToLowerInvariant();
            if (Array.IndexOf(Actions, v) >= 0) return v;
            Log.Error("config: " + mode + " = " + value + ": unknown dial action");
            return "none";
        }
    }

    // ------------------------------------------------------------------ config

    sealed class Config
    {
        // Map is read on the bridge thread and edited by the GUI: go through GetChord/SetChord.
        public readonly object Sync = new object();
        public readonly Dictionary<int, int[]> Map = new Dictionary<int, int[]>();
        public readonly HashSet<int> Unmapped = new HashSet<int>();
        public string JogMode = "jog";            // active dial mode: jog | shuttle | scroll
        public bool JogModeButtons = true;        // JOG / SHTL / SCRL buttons switch the mode
        readonly Dictionary<string, string> _dial = new Dictionary<string, string>
        {
            { "jog", "wheel" }, { "shuttle", "volume" }, { "scroll", "zoom" }
        };
        public int JogSpeed = 100;                // wheel speed, percent of each action's default
        public bool JogAccel = true;              // speed up scrolling/arrows on fast turns
        public int JogMaxSteps = 12;
        public bool JogInvert = false;
        public bool LedFeedback = false;
        public string LedsAtStart = "off";
        public int ReauthSeconds = 60;
        public bool KeyRepeat = false;
        public bool CloseToTray = true;
        public bool YieldToResolve = true;        // let go of the pad while DaVinci Resolve runs
        public string MappingView = "pad";        // GUI: "pad" (picture of the Speed Editor) or "list"
        public string LogPath;
        public string Path;

        public string GetDialAction(string mode)
        {
            lock (Sync)
            {
                string action;
                return _dial.TryGetValue(mode, out action) ? action : "none";
            }
        }

        public void SetDialAction(string mode, string action)
        {
            lock (Sync) { _dial[mode] = action; }
        }

        public int[] GetChord(int code)
        {
            lock (Sync)
            {
                int[] chord;
                return Map.TryGetValue(code, out chord) ? chord : null;
            }
        }

        /// <summary>Map a button to a chord; null unmaps it.</summary>
        public void SetChord(int code, int[] chord)
        {
            lock (Sync)
            {
                if (chord == null) { Map.Remove(code); Unmapped.Add(code); }
                else { Map[code] = chord; Unmapped.Remove(code); }
            }
        }

        /// <summary>Other buttons mapped to exactly the same chord as this one.</summary>
        public List<int> SameChord(int code)
        {
            var result = new List<int>();
            lock (Sync)
            {
                int[] mine;
                if (!Map.TryGetValue(code, out mine)) return result;
                string key = Keys.Format(mine);
                foreach (KeyValuePair<int, int[]> kv in Map)
                    if (kv.Key != code && Keys.Format(kv.Value) == key) result.Add(kv.Key);
            }
            return result;
        }

        public static string DefaultPath
        {
            get
            {
                return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(
                    System.Reflection.Assembly.GetExecutingAssembly().Location), "SpeedEditorKeys.ini");
            }
        }

        public static Config Load(string path)
        {
            Config cfg = new Config();
            cfg.Path = path;
            if (!File.Exists(path))
            {
                try { File.WriteAllText(path, DefaultIni(), new UTF8Encoding(false)); }
                catch (Exception e) { Log.Error("Could not write default config: " + e.Message); }
            }
            if (!File.Exists(path)) return cfg;

            string section = "";
            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant();
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                int hash = value.IndexOf('#');
                if (hash >= 0) value = value.Substring(0, hash).Trim();

                if (section == "keys")
                {
                    int code;
                    if (!Buttons.TryGetCode(key, out code))
                    {
                        Log.Error("config: unknown button '" + key + "'");
                        continue;
                    }
                    if (value.Length == 0 || value.Equals("NONE", StringComparison.OrdinalIgnoreCase))
                    {
                        cfg.Map.Remove(code);
                        cfg.Unmapped.Add(code);
                        continue;
                    }
                    try
                    {
                        cfg.Map[code] = Keys.ParseChord(value);
                        cfg.Unmapped.Remove(code);
                    }
                    catch (Exception e)
                    {
                        Log.Error("config: " + key + " -> " + value + ": " + e.Message);
                    }
                }
                else
                {
                    switch (key.ToLowerInvariant())
                    {
                        case "jog": case "jog_action": cfg.SetDialAction("jog", Dial.Parse(value, "jog")); break;
                        case "shuttle": cfg.SetDialAction("shuttle", Dial.Parse(value, "shuttle")); break;
                        case "scroll": cfg.SetDialAction("scroll", Dial.Parse(value, "scroll")); break;
                        case "jog_mode":
                            if (Array.IndexOf(Dial.Modes, value.ToLowerInvariant()) >= 0) cfg.JogMode = value.ToLowerInvariant();
                            break;
                        case "jog_mode_buttons": cfg.JogModeButtons = ParseBool(value, true); break;
                        case "jog_speed": cfg.JogSpeed = Math.Max(10, Math.Min(1000, ParseInt(value, 100))); break;
                        case "jog_accel": cfg.JogAccel = ParseBool(value, true); break;
                        case "jog_units": break;   // old setting from the position-based wheel code
                        case "jog_max_steps": cfg.JogMaxSteps = Math.Max(1, ParseInt(value, 12)); break;
                        case "jog_invert": cfg.JogInvert = ParseBool(value, false); break;
                        case "led_feedback": cfg.LedFeedback = ParseBool(value, false); break;
                        case "leds_at_start": cfg.LedsAtStart = value.ToLowerInvariant(); break;
                        case "reauth_seconds": cfg.ReauthSeconds = Math.Max(5, ParseInt(value, 60)); break;
                        case "key_repeat": cfg.KeyRepeat = ParseBool(value, false); break;
                        case "close_to_tray": cfg.CloseToTray = ParseBool(value, true); break;
                        case "yield_to_resolve": cfg.YieldToResolve = ParseBool(value, true); break;
                        case "mapping_view": cfg.MappingView = value.ToLowerInvariant() == "list" ? "list" : "pad"; break;
                        case "log": cfg.LogPath = value; break;
                    }
                }
            }
            return cfg;
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(Path)) return;
            // Write a temp file and swap it in, so a crash mid-write never leaves half a config.
            string tmp = Path + ".tmp";
            File.WriteAllText(tmp, ToIni(), new UTF8Encoding(false));
            if (File.Exists(Path)) File.Replace(tmp, Path, null);
            else File.Move(tmp, Path);
        }

        public string ToIni()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Speed Editor -> keyboard mapping");
            sb.AppendLine("# Keys are written as MOD+MOD+KEY, e.g. CTRL+ALT+F1, or just SPACE, or NONE.");
            sb.AppendLine();
            sb.AppendLine("[general]");
            AppendDialHelp(sb);
            sb.AppendLine("jog = " + GetDialAction("jog"));
            sb.AppendLine("shuttle = " + GetDialAction("shuttle"));
            sb.AppendLine("scroll = " + GetDialAction("scroll"));
            sb.AppendLine("jog_mode = " + JogMode);
            sb.AppendLine("# 0 = the JOG / SHTL / SCRL buttons send their keys like any other button");
            sb.AppendLine("jog_mode_buttons = " + (JogModeButtons ? "1" : "0"));
            sb.AppendLine("# wheel speed in percent (100 = default for each action), and acceleration on fast turns");
            sb.AppendLine("jog_speed = " + JogSpeed);
            sb.AppendLine("jog_accel = " + (JogAccel ? "1" : "0"));
            sb.AppendLine("jog_max_steps = " + JogMaxSteps);
            sb.AppendLine("jog_invert = " + (JogInvert ? "1" : "0"));
            sb.AppendLine("led_feedback = " + (LedFeedback ? "1" : "0"));
            sb.AppendLine("leds_at_start = " + LedsAtStart);
            sb.AppendLine("reauth_seconds = " + ReauthSeconds);
            sb.AppendLine("# repeat the key while a button is held, like a keyboard does");
            sb.AppendLine("key_repeat = " + (KeyRepeat ? "1" : "0"));
            sb.AppendLine("# GUI: closing the window keeps it running in the tray");
            sb.AppendLine("close_to_tray = " + (CloseToTray ? "1" : "0"));
            sb.AppendLine("# let go of the pad while DaVinci Resolve is running, take it back when it closes");
            sb.AppendLine("yield_to_resolve = " + (YieldToResolve ? "1" : "0"));
            sb.AppendLine("# GUI mapping editor: pad | list");
            sb.AppendLine("mapping_view = " + MappingView);
            sb.AppendLine("log = " + (LogPath ?? ""));
            sb.AppendLine();
            sb.AppendLine("[keys]");
            foreach (ButtonDef b in Buttons.All)
            {
                int[] chord = GetChord(b.Code);
                string text = chord != null ? Keys.Format(chord) : "NONE";
                sb.AppendLine(b.Name + " = " + text);
            }
            return sb.ToString();
        }

        static void AppendDialHelp(StringBuilder sb)
        {
            sb.AppendLine("# What the jog wheel does in each mode; the JOG / SHTL / SCRL buttons switch mode.");
            sb.AppendLine("# wheel | hwheel | volume | zoom | arrows | updown | ctrl_arrows | shift_arrows |");
            sb.AppendLine("# undo | tabs | alt_tab | desktops | media | none");
            sb.AppendLine("# or your own keys for left and right turns, e.g.  scroll = CTRL+MINUS, CTRL+EQUALS");
        }

        static int ParseInt(string s, int fallback)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        static bool ParseBool(string s, bool fallback)
        {
            s = s.Trim().ToLowerInvariant();
            if (s == "1" || s == "true" || s == "yes" || s == "on") return true;
            if (s == "0" || s == "false" || s == "no" || s == "off") return false;
            return fallback;
        }

        public static string DefaultIni()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Speed Editor -> keyboard mapping");
            sb.AppendLine("# Keys are written as MOD+MOD+KEY, e.g. CTRL+ALT+F1, or just SPACE, or NONE to disable.");
            sb.AppendLine("# Press a button on the pad and watch the Pad view to see which one it is.");
            sb.AppendLine();
            sb.AppendLine("[general]");
            AppendDialHelp(sb);
            sb.AppendLine("jog = wheel");
            sb.AppendLine("shuttle = volume");
            sb.AppendLine("scroll = zoom");
            sb.AppendLine("jog_mode = jog");
            sb.AppendLine("# 0 = the JOG / SHTL / SCRL buttons send their keys like any other button");
            sb.AppendLine("jog_mode_buttons = 1");
            sb.AppendLine("# wheel speed in percent (100 = default for each action), and acceleration on fast turns");
            sb.AppendLine("jog_speed = 100");
            sb.AppendLine("jog_accel = 1");
            sb.AppendLine("jog_max_steps = 12");
            sb.AppendLine("jog_invert = 0");
            sb.AppendLine("# light the lamp of the key being pressed (only some keys have lamps)");
            sb.AppendLine("led_feedback = 0");
            sb.AppendLine("leds_at_start = off");
            sb.AppendLine("# re-run the authentication handshake this often, in seconds");
            sb.AppendLine("reauth_seconds = 60");
            sb.AppendLine("# repeat the key while a button is held, like a keyboard does");
            sb.AppendLine("key_repeat = 0");
            sb.AppendLine("# GUI: closing the window keeps it running in the tray");
            sb.AppendLine("close_to_tray = 1");
            sb.AppendLine("# let go of the pad while DaVinci Resolve is running, take it back when it closes");
            sb.AppendLine("yield_to_resolve = 1");
            sb.AppendLine("log =");
            sb.AppendLine();
            sb.AppendLine("[keys]");
            sb.AppendLine("# --- row 1 ---");
            sb.AppendLine("SMART_INSERT = CTRL+ALT+F1");
            sb.AppendLine("APPEND = CTRL+ALT+F2");
            sb.AppendLine("RIPPLE_OVERWRITE = CTRL+ALT+F3");
            sb.AppendLine("CLOSE_UP = CTRL+ALT+F4");
            sb.AppendLine("PLACE_ON_TOP = CTRL+ALT+F5");
            sb.AppendLine("SOURCE_OVERWRITE = CTRL+ALT+F6");
            sb.AppendLine("IN = CTRL+ALT+F7");
            sb.AppendLine("OUT = CTRL+ALT+F8");
            sb.AppendLine("TRIM_IN = CTRL+ALT+F9");
            sb.AppendLine("TRIM_OUT = CTRL+ALT+F10");
            sb.AppendLine("ROLL = CTRL+ALT+F11");
            sb.AppendLine("SLIP_SOURCE = CTRL+ALT+F12");
            sb.AppendLine("SLIP_DEST = CTRL+ALT+SHIFT+F1");
            sb.AppendLine("TRANSITION_DURATION = CTRL+ALT+SHIFT+F2");
            sb.AppendLine("CUT = CTRL+ALT+SHIFT+F3");
            sb.AppendLine("DISSOLVE = CTRL+ALT+SHIFT+F4");
            sb.AppendLine("SMOOTH_CUT = CTRL+ALT+SHIFT+F5");
            sb.AppendLine();
            sb.AppendLine("# --- transport / left column ---");
            sb.AppendLine("SOURCE = CTRL+ALT+SHIFT+F6");
            sb.AppendLine("TIMELINE = CTRL+ALT+SHIFT+F7");
            sb.AppendLine("SHUTTLE = CTRL+ALT+SHIFT+F8");
            sb.AppendLine("JOG = CTRL+ALT+SHIFT+F9");
            sb.AppendLine("SCROLL = CTRL+ALT+SHIFT+F10");
            sb.AppendLine("SYNC_BIN = CTRL+ALT+SHIFT+F11");
            sb.AppendLine("AUDIO_LEVEL = CTRL+ALT+SHIFT+F12");
            sb.AppendLine("FULL_VIEW = CTRL+ALT+1");
            sb.AppendLine("TRANSITION = CTRL+ALT+2");
            sb.AppendLine("SPLIT = CTRL+ALT+3");
            sb.AppendLine("SNAP = CTRL+ALT+4");
            sb.AppendLine("RIPPLE_DELETE = CTRL+ALT+5");
            sb.AppendLine("ESC = CTRL+ALT+6");
            sb.AppendLine();
            sb.AppendLine("# --- camera row ---");
            sb.AppendLine("CAM1 = CTRL+ALT+7");
            sb.AppendLine("CAM2 = CTRL+ALT+8");
            sb.AppendLine("CAM3 = CTRL+ALT+9");
            sb.AppendLine("CAM4 = CTRL+ALT+0");
            sb.AppendLine("CAM5 = CTRL+ALT+Q");
            sb.AppendLine("CAM6 = CTRL+ALT+W");
            sb.AppendLine("CAM7 = CTRL+ALT+E");
            sb.AppendLine("CAM8 = CTRL+ALT+R");
            sb.AppendLine("CAM9 = CTRL+ALT+T");
            sb.AppendLine("LIVE_OVERWRITE = CTRL+ALT+Y");
            sb.AppendLine("VIDEO_ONLY = CTRL+ALT+U");
            sb.AppendLine("AUDIO_ONLY = CTRL+ALT+I");
            sb.AppendLine("STOP_PLAY = CTRL+ALT+O");
            sb.AppendLine();
            sb.AppendLine("# Example - plain Resolve-like shortcuts instead:");
            sb.AppendLine("# STOP_PLAY = SPACE");
            sb.AppendLine("# CUT = CTRL+B");
            sb.AppendLine("# SPLIT = CTRL+SHIFT+B");
            sb.AppendLine("# RIPPLE_DELETE = SHIFT+DELETE");
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ log

    static class Log
    {
        static readonly object Gate = new object();
        static StreamWriter _file;
        public static bool Quiet;
        public static bool Verbose;
        public static event Action<string> Sink;

        public static void Open(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                _file = new StreamWriter(path, true, new UTF8Encoding(false));
                _file.AutoFlush = true;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("cannot open log: " + e.Message);
            }
        }

        static void Write(string level, string message)
        {
            string line = string.Format("{0:yyyy-MM-dd HH:mm:ss} {1} {2}", DateTime.Now, level, message);
            lock (Gate)
            {
                if (!Quiet) Console.WriteLine(line);
                if (_file != null) _file.WriteLine(line);
            }
            Action<string> sink = Sink;
            if (sink != null) { try { sink(line); } catch { } }
        }

        public static void Info(string message) { Write("", message); }
        public static void Debug(string message) { if (Verbose) Write("  ", message); }
        public static void Error(string message) { Write("!", message); }
        public static void Close()
        {
            lock (Gate) { if (_file != null) { _file.Dispose(); _file = null; } }
        }
    }

    // ------------------------------------------------------------------ bridge

    enum BridgeState { Stopped, Searching, Busy, Yielded, Connected, Authenticated }

    sealed class Bridge : IDisposable
    {
        // Keyboard-like auto-repeat timing (Windows defaults are about 500 ms / 30 per second).
        const int RepeatDelayMs = 500;
        const int RepeatRateMs = 33;

        public Config Config = new Config();
        public volatile bool SendKeystrokes = true;

        /// <summary>
        /// Something in this app (the demo game) is using the pad: wheel and buttons are
        /// still reported through the events, but no keys are sent and the JOG / SHTL /
        /// SCRL buttons do not switch the wheel mode.
        /// </summary>
        public volatile bool Captured;

        public event Action<BridgeState, string> StateChanged;
        public event Action<ButtonDef, bool> ButtonChanged;
        public event Action<int, double, double> JogMoved;   // steps sent, turns moved, turns per second
        public event Action<bool, int> BatteryChanged;
        public event Action<byte[], int> RawReport;
        public event Action<string> DialModeChanged;

        // Alt+Tab mode keeps Alt down while the wheel turns and lets go once it stops.
        const int AltTabHoldMs = 900;
        bool _altTabHeld;
        DateTime _altTabUntil;

        Thread _thread;
        volatile bool _stop;
        volatile HidDevice _dev;

        readonly HashSet<int> _held = new HashSet<int>();
        readonly Dictionary<int, int[]> _active = new Dictionary<int, int[]>();
        readonly object _sync = new object();

        uint _ledBits;
        // Wheel: the pad reports angular velocity; rotation is velocity integrated over time.
        public const double VelocityPerTurn = 31700.0;   // velocity value for one turn per second
        const byte JogReportMode = 2;
        const double MaxGapSeconds = 0.05;               // no report for longer = the wheel had stopped
        DateTime _lastJogAt = DateTime.MinValue;
        double _lastVelocity;
        double _jogAccum;

        int _repeatCode = -1;     // button whose key is auto-repeating, -1 for none
        int _repeatVk;
        DateTime _repeatAt;

        string _lastProblem = "";

        // Stepping aside for DaVinci Resolve (Resolve.exe): checked about once a second.
        const string ResolveProcess = "Resolve";
        DateTime _resolveCheckAt;

        static bool ResolveRunning()
        {
            try
            {
                Process[] found = Process.GetProcessesByName(ResolveProcess);
                foreach (Process p in found) p.Dispose();
                return found.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        bool ShouldYield()
        {
            return Config.YieldToResolve && ResolveRunning();
        }
        DateTime _batteryAt;
        const int BatteryPollSeconds = 30;

        public string ProductName { get; private set; }
        public bool Bluetooth { get; private set; }
        public bool Running { get { return _thread != null && _thread.IsAlive; } }
        public BridgeState State { get; private set; }
        string _lastMessage = "";

        public Bridge()
        {
            Buttons.Init();
            State = BridgeState.Stopped;
            ProductName = "";
        }

        public void Start()
        {
            if (Running) return;
            _stop = false;
            _lastProblem = "";
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "SpeedEditor";
            _thread.Start();
        }

        public void Stop()
        {
            _stop = true;
            Thread t = _thread;
            if (t != null) t.Join(1500);
            _thread = null;
            ReleaseAll();
            SetState(BridgeState.Stopped, "stopped");
        }

        void SetState(BridgeState s, string message)
        {
            if (State == s && _lastMessage == message) return;
            State = s;
            _lastMessage = message;
            Action<BridgeState, string> h = StateChanged;
            if (h != null) { try { h(s, message); } catch { } }
        }

        /// <summary>Log a problem once, not on every retry.</summary>
        void Problem(string message)
        {
            if (message == _lastProblem) return;
            _lastProblem = message;
            Log.Error(message);
        }

        void RaiseButton(ButtonDef b, bool down)
        {
            Action<ButtonDef, bool> h = ButtonChanged;
            if (h != null) { try { h(b, down); } catch { } }
        }

        void RaiseJog(int steps, double turns, double speed)
        {
            Action<int, double, double> h = JogMoved;
            if (h != null) { try { h(steps, turns, speed); } catch { } }
        }

        bool Wait(int ms)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(ms);
            while (!_stop && DateTime.UtcNow < until) Thread.Sleep(50);
            return !_stop;
        }

        void Loop()
        {
            int failures = 0;
            while (!_stop)
            {
                if (ShouldYield())
                {
                    SetState(BridgeState.Yielded, "DaVinci Resolve is running - the pad is with Resolve until it closes");
                    Wait(1000);
                    continue;
                }

                HidDevice d = HidDevice.OpenSpeedEditor();
                if (d == null)
                {
                    SetState(BridgeState.Searching, "waiting for Speed Editor");
                    Wait(1500);
                    continue;
                }

                // Opening read/write fails while another program (Resolve) holds the device;
                // only the attribute-only open works then. Say so instead of failing auth.
                if (!d.ReadWrite)
                {
                    d.Dispose();
                    SetState(BridgeState.Busy, "Speed Editor is in use by another program (close DaVinci Resolve)");
                    Wait(2000);
                    continue;
                }

                _dev = d;
                ProductName = d.Product;
                Bluetooth = d.Bluetooth;
                SetState(BridgeState.Connected, "connected");

                if (!Session(d))
                {
                    Problem(d.AuthError.Length > 0 ? d.AuthError : "could not start a session");
                    d.Dispose();
                    _dev = null;
                    failures++;
                    SetState(BridgeState.Searching, "authentication failed, retrying");
                    Wait(Math.Min(10000, 1000 * failures));
                    continue;
                }

                failures = 0;
                _lastProblem = "";
                SetState(BridgeState.Authenticated, "running");
                DateTime lastAuth = DateTime.UtcNow;
                byte[] buf = new byte[Math.Max(13, d.InLen)];
                bool yielding = false;

                while (!_stop)
                {
                    if (DateTime.UtcNow >= _resolveCheckAt)
                    {
                        _resolveCheckAt = DateTime.UtcNow.AddSeconds(1);
                        if (ShouldYield()) { yielding = true; break; }
                    }

                    if ((DateTime.UtcNow - lastAuth).TotalSeconds >= Config.ReauthSeconds)
                    {
                        ReleaseAll();
                        if (!d.Authenticate())
                        {
                            Problem("re-" + d.AuthError);
                            break;
                        }
                        d.SetJogMode(JogReportMode);
                        _lastJogAt = DateTime.MinValue;
                        lastAuth = DateTime.UtcNow;
                    }

                    if (DateTime.UtcNow >= _batteryAt) PollBattery(d);

                    int timeout = 300;
                    if (_repeatCode >= 0)
                    {
                        int untilRepeat = (int)(_repeatAt - DateTime.UtcNow).TotalMilliseconds;
                        timeout = Math.Max(1, Math.Min(timeout, untilRepeat));
                    }
                    if (_altTabHeld)
                    {
                        int untilRelease = (int)(_altTabUntil - DateTime.UtcNow).TotalMilliseconds;
                        timeout = Math.Max(1, Math.Min(timeout, untilRelease));
                    }

                    Array.Clear(buf, 0, buf.Length);
                    int n = d.Read(buf, timeout);
                    if (n < 0) break;
                    if (n > 0) Dispatch(d, buf, n);
                    RepeatTick();
                    if (_altTabHeld && DateTime.UtcNow >= _altTabUntil) EndAltTab();
                }

                ReleaseAll();
                try
                {
                    d.SetLeds(0);
                    d.SetJogLeds(0);
                    if (yielding) d.SetJogMode(0);      // hand the wheel back in its default mode
                }
                catch { }
                d.Dispose();
                _dev = null;
                if (yielding) continue;                 // the top of the loop reports the pause
                if (!_stop)
                {
                    SetState(BridgeState.Searching, "device disconnected");
                    Wait(800);
                }
            }
            SetState(BridgeState.Stopped, "stopped");
        }

        bool Session(HidDevice d)
        {
            if (!d.Authenticate()) return false;
            d.SetJogMode(JogReportMode);
            _lastJogAt = DateTime.MinValue;
            _jogAccum = 0;
            ReleaseAll();
            _ledBits = Config.LedsAtStart == "all" ? 0x0003FFFFu : 0u;
            d.SetLeds(_ledBits);
            d.SetJogLeds(Dial.Lamp(Config.JogMode));
            PollBattery(d);
            return true;
        }

        void PollBattery(HidDevice d)
        {
            _batteryAt = DateTime.UtcNow.AddSeconds(BatteryPollSeconds);
            bool charging;
            int level;
            if (d.ReadBattery(out charging, out level)) RaiseBattery(charging, level);
        }

        void RaiseBattery(bool charging, int level)
        {
            Action<bool, int> h = BatteryChanged;
            if (h != null) { try { h(charging, level); } catch { } }
        }

        void Dispatch(HidDevice d, byte[] b, int n)
        {
            Action<byte[], int> raw = RawReport;
            if (raw != null) { try { raw(b, n); } catch { } }

            switch (b[0])
            {
                case 3:
                    if (n >= 6) OnJog(BitConverter.ToInt32(b, 2));
                    break;
                case 4:
                    if (n >= 13) OnKeys(d, b);
                    break;
                case 7:
                    // battery: sent by the device only when it changes (see ReadBattery)
                    if (n >= 3 && b[2] <= 100) RaiseBattery(b[1] != 0, b[2]);
                    break;
            }
        }

        void OnKeys(HidDevice d, byte[] b)
        {
            var now = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                int code = BitConverter.ToUInt16(b, 1 + i * 2);
                if (code != 0 && !now.Contains(code)) now.Add(code);
            }

            List<int> heldSnapshot;
            lock (_sync) { heldSnapshot = new List<int>(_held); }
            foreach (int code in heldSnapshot)
            {
                if (now.Contains(code)) continue;
                lock (_sync) { _held.Remove(code); }
                Release(code);
                RaiseButton(Buttons.Get(code), false);
            }
            foreach (int code in now)
            {
                bool added;
                lock (_sync) { added = _held.Add(code); }
                if (!added) continue;
                Press(d, code);
                RaiseButton(Buttons.Get(code), true);
            }
        }

        void Press(HidDevice d, int code)
        {
            if (Captured) return;
            Config cfg = Config;
            ButtonDef def = Buttons.Get(code);
            int mode = Dial.ModeOfButton(code);
            if (mode >= 0 && cfg.JogModeButtons)
            {
                SetDialMode(Dial.Modes[mode]);
                return;
            }
            int[] chord = cfg.GetChord(code);
            if (chord == null) return;
            if (SendKeystrokes)
            {
                Keys.ChordDown(chord);
                lock (_sync) { _active[code] = chord; }

                // Like a keyboard: the most recently pressed key repeats while held.
                int main = chord[chord.Length - 1];
                if (cfg.KeyRepeat && !Keys.IsModifier(main))
                {
                    _repeatVk = main;
                    _repeatAt = DateTime.UtcNow.AddMilliseconds(RepeatDelayMs);
                    _repeatCode = code;
                }
            }
            if (cfg.LedFeedback && def.LedBit >= 0)
            {
                _ledBits |= 1u << def.LedBit;
                d.SetLeds(_ledBits);
            }
        }

        void Release(int code)
        {
            if (code == _repeatCode) _repeatCode = -1;
            ButtonDef def = Buttons.Get(code);
            int[] chord = null;
            lock (_sync)
            {
                if (_active.TryGetValue(code, out chord)) _active.Remove(code);
            }
            if (chord != null) Keys.ChordUp(chord);
            if (Config.LedFeedback && def.LedBit >= 0)
            {
                _ledBits &= ~(1u << def.LedBit);
                HidDevice d = _dev;
                if (d != null) d.SetLeds(_ledBits);
            }
        }

        void RepeatTick()
        {
            if (_repeatCode < 0 || DateTime.UtcNow < _repeatAt) return;
            if (!SendKeystrokes || !Config.KeyRepeat) { _repeatCode = -1; return; }
            Keys.Repeat(_repeatVk);
            _repeatAt = DateTime.UtcNow.AddMilliseconds(RepeatRateMs);
        }

        /// <summary>Switch the wheel to another mode and light that mode's lamp.</summary>
        public void SetDialMode(string mode)
        {
            if (Array.IndexOf(Dial.Modes, mode) < 0) return;
            EndAltTab();
            Config.JogMode = mode;
            _jogAccum = 0;
            HidDevice d = _dev;
            if (d != null && d.IsOpen) d.SetJogLeds(Dial.Lamp(mode));
            Action<string> h = DialModeChanged;
            if (h != null) { try { h(mode); } catch { } }
        }

        public void ReleaseAll()
        {
            EndAltTab();
            _repeatCode = -1;
            List<int[]> chords;
            lock (_sync)
            {
                chords = new List<int[]>(_active.Values);
                _active.Clear();
                _held.Clear();
            }
            foreach (int[] chord in chords) Keys.ChordUp(chord);
        }

        /// <summary>
        /// One wheel report. The value is the wheel's current angular velocity, so the
        /// rotation since the last report is the average velocity times the time between
        /// reports. The pad goes quiet when the wheel stops (it never sends a final 0),
        /// hence the gap limit. Output is accumulated in steps of the current action,
        /// with leftovers kept so slow turns still step, and dropped on a reversal so the
        /// wheel answers immediately when you change direction.
        /// </summary>
        void OnJog(int velocity)
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastJogAt).TotalSeconds;
            double previous = dt > 2 * MaxGapSeconds ? 0 : _lastVelocity;
            _lastJogAt = now;
            _lastVelocity = velocity;
            if (dt > MaxGapSeconds) dt = MaxGapSeconds;

            double turns = (previous + velocity) / 2.0 * dt / VelocityPerTurn;
            double speed = Math.Abs(velocity) / VelocityPerTurn;          // turns per second
            if (turns == 0) return;

            Config cfg = Config;
            if (cfg.JogInvert) turns = -turns;
            if (Captured) { RaiseJog(0, turns, speed); return; }

            string action = cfg.GetDialAction(cfg.JogMode);
            double stepsPerTurn;
            bool smooth, accelerate;
            Dial.Feel(action, out stepsPerTurn, out smooth, out accelerate);
            double gain = cfg.JogSpeed / 100.0;
            if (accelerate && cfg.JogAccel) gain *= Acceleration(speed);

            double amount = turns * stepsPerTurn * gain;
            if (_jogAccum != 0 && Math.Sign(amount) != Math.Sign(_jogAccum)) _jogAccum = 0;
            _jogAccum += amount;

            int steps;
            if (smooth)
            {
                // Mouse wheel in 1/120 notch units for smooth scrolling.
                int wheel = (int)(_jogAccum * 120);
                if (wheel == 0) { RaiseJog(0, turns, speed); return; }
                _jogAccum -= wheel / 120.0;
                int cap = cfg.JogMaxSteps * 120;
                if (wheel > cap) wheel = cap;
                if (wheel < -cap) wheel = -cap;
                if (SendKeystrokes)
                {
                    if (action == "hwheel") Keys.HWheelRaw(wheel);    // forward = right
                    else Keys.WheelRaw(-wheel);                       // forward = down
                }
                steps = wheel > 0 ? Math.Max(1, wheel / 120) : Math.Min(-1, wheel / 120);
            }
            else
            {
                steps = (int)_jogAccum;
                if (steps == 0) { RaiseJog(0, turns, speed); return; }
                _jogAccum -= steps;
                if (steps > cfg.JogMaxSteps) steps = cfg.JogMaxSteps;
                if (steps < -cfg.JogMaxSteps) steps = -cfg.JogMaxSteps;
                if (SendKeystrokes) EmitJog(action, steps);
            }
            RaiseJog(steps, turns, speed);
        }

        /// <summary>1x up to one turn per second, rising to 3x at four turns per second.</summary>
        static double Acceleration(double turnsPerSecond)
        {
            if (turnsPerSecond <= 1) return 1;
            if (turnsPerSecond >= 4) return 3;
            return 1 + 2 * (turnsPerSecond - 1) / 3;
        }

        const int VK_TAB = 0x09, VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;

        void EmitJog(string action, int steps)
        {
            int n = Math.Abs(steps);
            bool fwd = steps > 0;
            switch (action)
            {
                case "none": return;
                case "zoom":                                                    // forward = zoom in
                    Keys.Down(Keys.VK_CONTROL);
                    Keys.Wheel(steps);
                    Keys.Up(Keys.VK_CONTROL);
                    return;
                case "volume": TapN(fwd ? 0xAF : 0xAE, n); return;
                case "media": TapN(fwd ? 0xB0 : 0xB1, n); return;
                case "arrows": TapN(fwd ? VK_RIGHT : VK_LEFT, n); return;
                case "updown": TapN(fwd ? VK_DOWN : VK_UP, n); return;
                case "ctrl_arrows": HoldTap(Keys.VK_CONTROL, fwd ? VK_RIGHT : VK_LEFT, n); return;
                case "shift_arrows": HoldTap(Keys.VK_SHIFT, fwd ? VK_RIGHT : VK_LEFT, n); return;
                case "undo": HoldTap(Keys.VK_CONTROL, fwd ? 0x59 : 0x5A, n); return;   // Ctrl+Y / Ctrl+Z
                case "tabs":
                    ChordN(fwd ? new[] { Keys.VK_CONTROL, VK_TAB } : new[] { Keys.VK_CONTROL, Keys.VK_SHIFT, VK_TAB }, n);
                    return;
                case "desktops": ChordN(new[] { Keys.VK_CONTROL, Keys.VK_LWIN, fwd ? VK_RIGHT : VK_LEFT }, n); return;
                case "alt_tab": AltTab(fwd, n); return;
            }
            int[] left, right;
            if (Dial.TryParseCustom(action, out left, out right)) ChordN(fwd ? right : left, n);
        }

        static void TapN(int vk, int n)
        {
            for (int i = 0; i < n; i++) Keys.Tap(vk);
        }

        static void HoldTap(int modifier, int vk, int n)
        {
            Keys.Down(modifier);
            TapN(vk, n);
            Keys.Up(modifier);
        }

        static void ChordN(int[] chord, int n)
        {
            for (int i = 0; i < n; i++)
            {
                Keys.ChordDown(chord);
                Keys.ChordUp(chord);
            }
        }

        void AltTab(bool fwd, int n)
        {
            lock (_sync)
            {
                if (!_altTabHeld)
                {
                    Keys.Down(Keys.VK_MENU);
                    _altTabHeld = true;
                }
                _altTabUntil = DateTime.UtcNow.AddMilliseconds(AltTabHoldMs);
            }
            for (int i = 0; i < n; i++)
            {
                if (fwd) Keys.Tap(VK_TAB);
                else HoldTap(Keys.VK_SHIFT, VK_TAB, 1);
            }
        }

        /// <summary>Let go of Alt after Alt+Tab mode, which switches to the chosen window.</summary>
        void EndAltTab()
        {
            bool release;
            lock (_sync)
            {
                release = _altTabHeld;
                _altTabHeld = false;
            }
            if (release) Keys.Up(Keys.VK_MENU);
        }

        public void TestLeds(bool all)
        {
            HidDevice d = _dev;
            if (d == null || !d.IsOpen) return;
            _ledBits = all ? 0x0003FFFFu : 0u;
            d.SetLeds(_ledBits);
            d.SetJogLeds(all ? (byte)0x07 : Dial.Lamp(Config.JogMode));
        }

        /// <summary>Set the key lamps directly (bit numbers are ButtonDef.LedBit).</summary>
        public void SetKeyLamps(uint bits)
        {
            HidDevice d = _dev;
            if (d == null || !d.IsOpen) return;
            _ledBits = bits;
            d.SetLeds(bits);
        }

        /// <summary>Back to normal after a lamp test: keys per leds_at_start, wheel lamp = mode.</summary>
        public void RestoreLeds()
        {
            HidDevice d = _dev;
            if (d == null || !d.IsOpen) return;
            _ledBits = Config.LedsAtStart == "all" ? 0x0003FFFFu : 0u;
            d.SetLeds(_ledBits);
            d.SetJogLeds(Dial.Lamp(Config.JogMode));
        }

        public void SetJogLeds(byte bits)
        {
            HidDevice d = _dev;
            if (d != null && d.IsOpen) d.SetJogLeds(bits);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
