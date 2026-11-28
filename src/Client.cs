using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SpeedEditorKeys
{
    static class MixClient
    {
        const string Device = @"\\.\ResolveSpeedEditorMix0";
        const uint Exchange = 0x22E004;
        static volatile bool stopping;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputSize,
            [Out] byte[] output, int outputSize, out int bytes, IntPtr overlapped);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

        internal static Dictionary<int, int[]> LoadMap(string[] lines)
        {
            Buttons.Init();
            var map = new Dictionary<int, int[]>();
            foreach (string raw in lines) {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split('=');
                int code;
                if (parts.Length != 2 || !Buttons.TryGetCode(parts[0], out code) || map.ContainsKey(code))
                    throw new FormatException("Invalid or repeated mapping: " + line);
                map.Add(code, Keys.ParseChord(parts[1]));
            }
            return map;
        }

        static void Change(ulong oldState, ulong newState, Dictionary<int, int[]> map,
                           Action<int[]> down, Action<int[]> up)
        {
            foreach (var item in map) {
                ulong bit = 1UL << item.Key;
                if ((oldState & bit) != 0 && (newState & bit) == 0) up(item.Value);
            }
            foreach (var item in map) {
                ulong bit = 1UL << item.Key;
                if ((oldState & bit) == 0 && (newState & bit) != 0) down(item.Value);
            }
        }

        static int Probe()
        {
            int found = 0;
            foreach (HidDevice d in HidDevice.Enumerate()) using (d) {
                if (d.Pid != HidDevice.SPEED_EDITOR_PID || d.UsagePage != 0xff00) continue;
                Console.WriteLine("Present: {0}, {1}, input/output/feature {2}/{3}/{4}",
                    d.Product, d.Bluetooth ? "Bluetooth" : "USB", d.InLen, d.OutLen, d.FeatLen);
                found++;
            }
            using (var h = OpenControl()) {
                if (!h.IsInvalid) Console.WriteLine("Mix driver control available.");
                else Console.WriteLine("Mix driver control: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            }
            return found == 0 ? 2 : 0;
        }

        static SafeFileHandle OpenControl()
        {
            return CreateFile(Device, 0xc0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
        }

        internal static bool Run(Dictionary<int, int[]> map, Func<bool> stop, Action<int> connected, Action<uint> report)
        {
            using (Process self = Process.GetCurrentProcess()) {
                foreach (Process resolve in Process.GetProcessesByName("Resolve")) using (resolve) {
                    if (resolve.SessionId != self.SessionId) continue;
                    Session(resolve, map, stop, connected, report);
                    return true;
                }
            }
            return false;
        }

        static void Session(Process resolve, Dictionary<int, int[]> map, Func<bool> stop,
                            Action<int> connected, Action<uint> report)
        {
            using (var h = OpenControl()) {
                if (h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                ulong mask = 0, held = 0, physical = 0;
                foreach (int code in map.Keys) mask |= 1UL << code;
                byte[] input = new byte[16], output = new byte[8 + 128*8];
                BitConverter.GetBytes(1).CopyTo(input, 0);
                BitConverter.GetBytes(resolve.Id).CopyTo(input, 4);
                BitConverter.GetBytes(mask).CopyTo(input, 8);
                uint reports = 0;
                try {
                    bool connectedToFilter = false;
                    while (!stop() && !resolve.HasExited) {
                        int bytes;
                        if (!DeviceIoControl(h, Exchange, input, input.Length, output, output.Length, out bytes, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (!connectedToFilter) {
                            connected(resolve.Id);
                            connectedToFilter = true;
                        }
                        if (bytes < 8) throw new IOException("Unexpected driver response");
                        uint count = BitConverter.ToUInt32(output, 4);
                        if (count > 128 || bytes != 8 + 8*count) throw new IOException("Unexpected driver response");
                        uint foreground;
                        GetWindowThreadProcessId(GetForegroundWindow(), out foreground);
                        if (foreground != resolve.Id && held != 0) {
                            Change(held, 0, map, Keys.ChordDown, Keys.ChordUp);
                            held = 0;
                        }
                        for (int i = 0; i < count; i++) {
                            ulong next = BitConverter.ToUInt64(output, 8+i*8);
                            // Only new presses in the foreground generate shortcuts.
                            ulong wanted = (held & next) | (foreground == resolve.Id ? next & ~physical : 0);
                            Change(held, wanted, map, Keys.ChordDown, Keys.ChordUp);
                            physical = next;
                            held = wanted;
                        }
                        uint total = BitConverter.ToUInt32(output, 0);
                        if (total != reports && (mask == 0 || reports == 0)) report(total);
                        reports = total;
                        Thread.Sleep(8);
                    }
                } finally {
                    Change(held, 0, map, Keys.ChordDown, Keys.ChordUp);
                }
            }
        }

        static int SelfTest()
        {
            var map = LoadMap(new string[]{"# native except", "CAM 1 = F13", "CAM2=CTRL+J"});
            var events = new List<string>();
            Action<int[]> down = c => events.Add("+" + Keys.Format(c));
            Action<int[]> up = c => events.Add("-" + Keys.Format(c));
            ulong a = 1UL << 0x33, b = 1UL << 0x34;
            Change(0, a, map, down, up);
            Change(a, a, map, down, up);
            Change(a, a | b, map, down, up);
            Change(a | b, b, map, down, up);
            Change(b, 0, map, down, up);
            if (string.Join(",", events) != "+F13,+CTRL+J,-F13,-CTRL+J") return 1;
            Console.WriteLine("Mapping and key transition tests passed.");
            return 0;
        }

        static int Main(string[] args)
        {
            try {
                if (args.Length == 1 && args[0] == "--selftest") return SelfTest();
                if (args.Length == 1 && args[0] == "--probe") return Probe();
                bool observe = args.Length == 1 && args[0] == "--observe";
                if (!observe && args.Length != 0) throw new ArgumentException("Usage: ResolveMixClient [--probe|--observe|--selftest]");
                var map = LoadMap(observe ? new string[0] : File.ReadAllLines(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ResolveMix.ini")));
                Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e) { e.Cancel = true; stopping = true; };
                if (Run(map, () => stopping,
                        pid => Console.WriteLine("Resolve PID {0}. Waiting for key reports. Ctrl+C ends this session.", pid),
                        count => Console.WriteLine("Resolve key reports: " + count))) return 0;
                Console.Error.WriteLine("Start Resolve in this Windows session first.");
                return 2;
            } catch (Exception ex) {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
