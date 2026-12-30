using System;
using System.Diagnostics;
using System.Threading;

namespace G923LedPlugin
{
    internal interface ILedLog
    {
        void Info(string message);
        void Warn(string message);
        /// <summary>Detailed protocol output, written only when diagnostics are enabled.</summary>
        void Diag(string message);
    }

    /// <summary>An opened wheel. Its LEDs are off right after connecting.</summary>
    internal interface IWheel : IDisposable
    {
        string Name { get; }
        int MaxLevel { get; }
        /// <summary>Minimum time between two LED writes.</summary>
        int MinWriteGapMs { get; }
        /// <summary>Shortest blink phase the wheel can show evenly.</summary>
        int MinBlinkMs { get; }
        /// <summary>Resend the current level after this time; 0 = never.</summary>
        int KeepAliveMs { get; }
        void SetLevel(int level);
    }

    /// <summary>
    /// Owns the wheel on a single background thread: connecting, blinking and all HID writes happen there,
    /// so SimHub's data thread is never blocked and streams need no locking.
    /// </summary>
    internal sealed class LedController
    {
        private const int ACTIVE_TICK_MS = 15;
        private const int IDLE_TICK_MS = 100;
        private const int TARGET_TIMEOUT_MS = 2000;
        private const int MAX_WRITE_ERRORS = 5;
        private const int WRITE_RETRY_MS = 160;
        // Reconnecting too eagerly has caused force feedback dropouts, so keep retries spaced out.
        private const int RECONNECT_MIN_MS = 3000;
        private const int RECONNECT_MAX_MS = 30000;
        private const int TEST_STEP_MS = 250;
        private const int TEST_BLINK_MS = 2000;

        private readonly Func<IWheel> _connect;
        private readonly LedSettings _settings;
        private readonly ILedLog _log;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private readonly object _targetLock = new object();

        private LedTarget _target;
        private long _targetTime;
        private long _testStart = -1;

        private Thread _thread;
        private volatile bool _stop;
        private volatile string _wheelName;
        private volatile int _level;

        // Worker thread only
        private IWheel _wheel;
        private int _sentLevel;
        private long _lastWrite;
        private int _writeErrors;
        private long _nextConnect;
        private int _reconnectDelay = RECONNECT_MIN_MS;
        private bool _missingLogged;
        private long _blinkStart = -1;

        /// <param name="connect">Finds and opens a wheel; returns null when there is none.</param>
        public LedController(Func<IWheel> connect, LedSettings settings, ILedLog log)
        {
            _connect = connect;
            _settings = settings;
            _log = log;
        }

        /// <summary>Name of the connected wheel, or null.</summary>
        public string WheelName => _wheelName;
        public int Level => _level;

        public void Start()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "G923Led" };
            _thread.Start();
        }

        /// <summary>Turns the LEDs off, closes the wheel and ends the thread.</summary>
        public void Stop()
        {
            _stop = true;
            _wake.Set();
            if (_thread != null && !_thread.Join(3000)) _log.Warn("LED thread did not stop in time");
        }

        public void SetTarget(LedTarget target)
        {
            lock (_targetLock)
            {
                _target = target;
                _targetTime = _clock.ElapsedMilliseconds;
            }
        }

        /// <summary>Lights the LEDs one by one, blinks, then returns to normal.</summary>
        public void StartTest()
        {
            lock (_targetLock) _testStart = _clock.ElapsedMilliseconds;
            _wake.Set();
        }

        private void Run()
        {
            while (!_stop)
            {
                bool active = false;
                try
                {
                    long now = _clock.ElapsedMilliseconds;
                    if (_wheel == null && now >= _nextConnect) TryConnect();
                    if (_wheel != null) active = Update(_clock.ElapsedMilliseconds);
                }
                catch (Exception ex) { _log.Warn("LED thread: " + ex.Message); }

                _wake.WaitOne(active ? ACTIVE_TICK_MS : IDLE_TICK_MS);
            }
            CloseWheel();
        }

        private void TryConnect()
        {
            IWheel wheel = null;
            try { wheel = _connect(); }
            catch (Exception ex) { _log.Diag("Connect: " + ex.Message); }

            if (wheel == null)
            {
                // Logged once per disconnect, not on every retry.
                if (!_missingLogged) _log.Warn("No compatible wheel found, will keep looking");
                _missingLogged = true;
                _nextConnect = _clock.ElapsedMilliseconds + _reconnectDelay;
                _reconnectDelay = Math.Min(_reconnectDelay * 2, RECONNECT_MAX_MS);
                return;
            }

            _wheel = wheel;
            _wheelName = wheel.Name;
            _sentLevel = _level = 0;
            _writeErrors = 0;
            _lastWrite = _clock.ElapsedMilliseconds;
            _reconnectDelay = RECONNECT_MIN_MS;
            _missingLogged = false;
            _log.Info("Connected: " + wheel.Name);
        }

        /// <returns>True while the LEDs are in use and need fast updates.</returns>
        private bool Update(long now)
        {
            int level = DesiredLevel(now, out bool active);

            long sinceWrite = now - _lastWrite;
            bool due = level != _sentLevel
                ? sinceWrite >= (_writeErrors > 0 ? WRITE_RETRY_MS : _wheel.MinWriteGapMs)
                : _wheel.KeepAliveMs > 0 && sinceWrite >= _wheel.KeepAliveMs;
            if (!due) return active || level != _sentLevel;

            _lastWrite = now;
            try
            {
                _wheel.SetLevel(level);
                _sentLevel = _level = level;
                _writeErrors = 0;
            }
            catch (Exception ex)
            {
                _sentLevel = -1; // unknown state: write again
                _writeErrors++;
                _log.Diag($"Write error #{_writeErrors}: {ex.Message}");
                if (_writeErrors >= MAX_WRITE_ERRORS)
                {
                    _log.Warn("Wheel disconnected: " + ex.Message);
                    CloseWheel();
                    _missingLogged = true;
                    _nextConnect = _clock.ElapsedMilliseconds + RECONNECT_MIN_MS;
                }
            }
            return true;
        }

        private int DesiredLevel(long now, out bool active)
        {
            LedTarget target;
            long targetTime, testStart;
            lock (_targetLock) { target = _target; targetTime = _targetTime; testStart = _testStart; }

            bool blinkAllowed = _settings.BlinkAtRedline;
            if (testStart >= 0)
            {
                long t = now - testStart;
                long sweep = (long)TEST_STEP_MS * _wheel.MaxLevel;
                if (t < sweep)
                {
                    active = true;
                    _blinkStart = -1;
                    return (int)Math.Max(0, t / TEST_STEP_MS) + 1;
                }
                if (t < sweep + TEST_BLINK_MS)
                {
                    target = new LedTarget { Progress = 1, AtRedline = true };
                    blinkAllowed = true;
                }
                else
                {
                    lock (_targetLock) if (_testStart == testStart) _testStart = -1;
                    testStart = -1;
                }
            }

            // Telemetry stopped without a final "game not running" update, or LEDs switched off by the user.
            if (testStart < 0 && (!_settings.Enabled || now - targetTime > TARGET_TIMEOUT_MS)) target = LedTarget.Off;

            active = target.Progress > 0;
            if (!target.AtRedline || !blinkAllowed)
            {
                _blinkStart = -1;
                return LedLogic.ToLevel(target.Progress, _wheel.MaxLevel);
            }

            if (_blinkStart < 0) _blinkStart = now;
            int half = Math.Max(_settings.BlinkIntervalMs, _wheel.MinBlinkMs);
            return LedLogic.BlinkOn(now - _blinkStart, half) ? _wheel.MaxLevel : 0;
        }

        private void CloseWheel()
        {
            if (_wheel == null) return;
            if (_sentLevel != 0) try { _wheel.SetLevel(0); } catch { }
            try { _wheel.Dispose(); } catch { }
            _wheel = null;
            _wheelName = null;
            _level = 0;
        }
    }
}
