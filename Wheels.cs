using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HidSharp;

namespace G923LedPlugin
{
    /// <summary>Finds supported wheels and opens the interface that controls the LEDs.</summary>
    internal static class WheelFinder
    {
        private const int VID_LOGITECH = 0x046D;

        private static readonly Dictionary<int, string> ClassicWheels = new Dictionary<int, string>
        {
            { 0xC266, "G923 (PlayStation/PC)" },
            { 0xC24F, "G923 / G29 (PlayStation/PC)" }, // G29 id, also reported by some G923 PS4 wheels (issue 5)
        };

        private static readonly Dictionary<int, string> HidppWheels = new Dictionary<int, string>
        {
            { 0xC26D, "G923 (Xbox/PC)" },
            { 0xC26E, "G923 (Xbox/PC)" },
        };

        public static IWheel Connect(ILedLog log)
        {
            var devices = DeviceList.Local.GetHidDevices(VID_LOGITECH).ToList();
            foreach (var d in devices)
                log.Diag($"Found PID=0x{d.ProductID:X4} maxOut={MaxOut(d)} path={d.DevicePath}");

            return ClassicWheel.TryOpen(devices.Where(d => ClassicWheels.ContainsKey(d.ProductID)), ClassicWheels, log)
                ?? HidppWheel.TryOpen(devices.Where(d => HidppWheels.ContainsKey(d.ProductID)), HidppWheels, log);
        }

        internal static int MaxOut(HidDevice d)
        {
            try { return d.GetMaxOutputReportLength(); } catch { return -1; }
        }

        internal static bool PathHas(HidDevice d, string part) =>
            (d.DevicePath ?? "").IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>PlayStation-type wheels: one plain HID report with a bitmask of five LEDs.</summary>
    internal sealed class ClassicWheel : IWheel
    {
        private const int REPORT_LENGTH = 8;
        private const uint USAGE_JOYSTICK = 0x00010004;

        private readonly HidStream _stream;

        private ClassicWheel(HidStream stream, string name) { _stream = stream; Name = name; }

        public string Name { get; }
        public int MaxLevel => 5;
        public int MinWriteGapMs => 15;
        public int MinBlinkMs => 50;
        public int KeepAliveMs => 0;

        public static IWheel TryOpen(IEnumerable<HidDevice> devices, Dictionary<int, string> names, ILedLog log)
        {
            // The LEDs belong to the joystick interface. The wheel's other interfaces (HID++, TrueForce)
            // may accept the write too without doing anything, so try the joystick first.
            var candidates = devices
                .Where(d => { int len = WheelFinder.MaxOut(d); return len < 0 || len >= REPORT_LENGTH; })
                .OrderByDescending(IsJoystick)
                .ThenByDescending(d => WheelFinder.PathHas(d, "mi_00"));

            foreach (var d in candidates)
            {
                HidStream stream = null;
                try
                {
                    stream = d.Open();
                    stream.ReadTimeout = stream.WriteTimeout = 250;
                    var wheel = new ClassicWheel(stream, names[d.ProductID]);
                    wheel.SetLevel(0);
                    log.Diag("LED interface: " + d.DevicePath);
                    return wheel;
                }
                catch (Exception ex)
                {
                    log.Diag($"Open failed ({d.DevicePath}): {ex.Message}");
                    try { stream?.Dispose(); } catch { }
                }
            }
            return null;
        }

        private static bool IsJoystick(HidDevice d)
        {
            try
            {
                return d.GetReportDescriptor().DeviceItems
                    .Any(i => i.Usages.GetAllValues().Contains(USAGE_JOYSTICK));
            }
            catch { return false; }
        }

        public void SetLevel(int level)
        {
            byte mask = (byte)((1 << level) - 1);
            _stream.Write(new byte[REPORT_LENGTH] { 0x00, 0xF8, 0x12, mask, 0x00, 0x00, 0x00, 0x01 });
        }

        public void Dispose() => _stream.Dispose();
    }

    /// <summary>
    /// Xbox-type wheels, controlled with HID++ feature 0x807A (rev lights).
    /// The G923 Xbox/PC exposes two HID++ collections: col02 (20 bytes) takes commands and
    /// col03 (64 bytes) returns replies. It has no 7-byte collection, so every command is a 20-byte report.
    /// </summary>
    internal sealed class HidppWheel : IWheel
    {
        private const int LEN_LONG = 20;
        private const int LEN_VERY_LONG = 64;
        private const byte REP_LONG = 0x11;
        private const byte DEV_WIRED = 0xFF;
        private const byte ROOT_INDEX = 0x00;
        private const byte ROOT_GET_FEATURE = 0x0B; // function 0, software id 0xB
        private const ushort PAGE_REV_LIGHTS = 0x807A;
        private const byte SOFTWARE_ID = 0x0D;
        private const byte ERROR_HIDPP20 = 0xFF;
        private const byte ERROR_HIDPP10 = 0x8F;
        private const int ARM_GAP_MS = 4;

        private readonly HidStream _cmd;
        private readonly HidStream _reply; // may be null: replies are then read from _cmd
        private readonly ILedLog _log;
        private byte _feature;

        private HidppWheel(HidStream cmd, HidStream reply, string name, ILedLog log)
        {
            _cmd = cmd; _reply = reply; Name = name; _log = log;
        }

        public string Name { get; }
        public int MaxLevel => 10;
        // Sending faster than this has disturbed force feedback.
        public int MinWriteGapMs => 160;
        public int MinBlinkMs => 200;
        public int KeepAliveMs => 5000;

        public static IWheel TryOpen(IEnumerable<HidDevice> devices, Dictionary<int, string> names, ILedLog log)
        {
            // Collections of one interface share the path up to "&col". mi_01 / mi_02 carry TrueForce.
            var groups = devices
                .Where(d => !WheelFinder.PathHas(d, "mi_01") && !WheelFinder.PathHas(d, "mi_02"))
                .GroupBy(d => Stem(d.DevicePath ?? ""), StringComparer.OrdinalIgnoreCase);

            foreach (var group in groups)
            {
                var cmdDev = group.FirstOrDefault(d => WheelFinder.MaxOut(d) == LEN_LONG);
                if (cmdDev == null) { log.Diag("No 20-byte collection: " + group.Key); continue; }
                var replyDev = group.FirstOrDefault(d => WheelFinder.MaxOut(d) == LEN_VERY_LONG);

                HidppWheel wheel = null;
                HidStream cmd = null, reply = null;
                try
                {
                    cmd = Open(cmdDev);
                    if (replyDev != null)
                        try { reply = Open(replyDev); }
                        catch (Exception ex) { log.Diag("Reply collection unavailable: " + ex.Message); }

                    wheel = new HidppWheel(cmd, reply, names[cmdDev.ProductID], log);
                    if (wheel.FindFeature())
                    {
                        wheel.Arm();
                        wheel.SetLevel(0);
                        return wheel;
                    }
                    log.Diag("Rev lights feature not available: " + group.Key);
                }
                catch (Exception ex) { log.Diag($"HID++ init failed ({group.Key}): {ex.Message}"); }

                try { cmd?.Dispose(); } catch { }
                try { reply?.Dispose(); } catch { }
            }
            return null;
        }

        private static string Stem(string path)
        {
            int i = path.IndexOf("&col", StringComparison.OrdinalIgnoreCase);
            return i > 0 ? path.Substring(0, i) : path;
        }

        private static HidStream Open(HidDevice d)
        {
            var s = d.Open(new OpenConfiguration());
            s.ReadTimeout = s.WriteTimeout = 250;
            return s;
        }

        /// <summary>Asks the wheel for the index of the rev lights feature.</summary>
        private bool FindFeature()
        {
            Send(ROOT_INDEX, ROOT_GET_FEATURE, PAGE_REV_LIGHTS >> 8, PAGE_REV_LIGHTS & 0xFF);
            foreach (var s in new[] { _reply, _cmd })
            {
                if (s == null) continue;
                if (!ReadFeatureReply(s, out _feature)) return false;
                if (_feature != 0) return true;
            }
            return false;
        }

        /// <returns>False when the wheel answered with an error, so there is no point in reading further.</returns>
        private bool ReadFeatureReply(HidStream s, out byte index)
        {
            index = 0;
            var buf = new byte[LEN_VERY_LONG];
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int n;
                try { n = s.Read(buf, 0, buf.Length); }
                catch (TimeoutException) { return true; }

                if (n < 5 || buf[1] != DEV_WIRED) continue;
                // Error reply: [report][device][error marker][feature][function]...
                if ((buf[2] == ERROR_HIDPP20 || buf[2] == ERROR_HIDPP10) && buf[3] == ROOT_INDEX && buf[4] == ROOT_GET_FEATURE)
                {
                    _log.Diag("getFeature error: " + BitConverter.ToString(buf, 0, Math.Min(n, 8)));
                    return false;
                }
                if (buf[2] != ROOT_INDEX) continue;
                if (buf[4] != 0 && buf[4] < 0x80)
                {
                    index = buf[4];
                    _log.Diag($"Rev lights feature index 0x{index:X2}");
                    return true;
                }
            }
            return true;
        }

        /// <summary>Start sequence that hands control of the LEDs to us.</summary>
        private void Arm()
        {
            Send(_feature, Fn(0)); Thread.Sleep(ARM_GAP_MS);
            Send(_feature, Fn(1)); Thread.Sleep(ARM_GAP_MS);
            Send(_feature, Fn(2)); Thread.Sleep(ARM_GAP_MS);
            Send(_feature, Fn(3), 0x02); Thread.Sleep(ARM_GAP_MS);
            Send(_feature, Fn(0)); Thread.Sleep(ARM_GAP_MS);
        }

        public void SetLevel(int level)
        {
            Send(_feature, Fn(2));
            Send(_feature, Fn(6), 0x00, 0x01, 0x00, 0x0A, 0x00, (byte)level);
        }

        private static byte Fn(int function) => (byte)((function << 4) | SOFTWARE_ID);

        private void Send(byte feature, byte function, params byte[] args)
        {
            var report = new byte[LEN_LONG];
            report[0] = REP_LONG; report[1] = DEV_WIRED; report[2] = feature; report[3] = function;
            Array.Copy(args, 0, report, 4, args.Length);
            _cmd.Write(report);
        }

        public void Dispose()
        {
            try { _cmd.Dispose(); } catch { }
            try { _reply?.Dispose(); } catch { }
        }
    }
}
