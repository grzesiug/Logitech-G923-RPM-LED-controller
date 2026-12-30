using System;
using System.Windows.Controls;
using System.Windows.Media;
using GameReaderCommon;
using log4net;
using SimHub.Plugins;

namespace G923LedPlugin
{
    [PluginDescription("RPM LED controller for Logitech G923 (PS/PC & Xbox/PC) and G29")]
    [PluginAuthor("Grzegorz Ginalski")]
    [PluginName(PluginTitle)]
    public class G923LedPlugin : IPlugin, IDataPlugin, IWPFSettingsV2
    {
        private const string PluginTitle = "G923 LED Plugin v1.4.0";
        private const string SettingsKey = "GeneralSettings";

        private LedController _controller;

        public PluginManager PluginManager { get; set; }
        public LedSettings Settings { get; private set; }

        public string LeftMenuTitle => "G923 LED";
        public ImageSource PictureIcon => CreateIcon();

        /// <summary>Name of the connected wheel, or null.</summary>
        public string WheelName => _controller?.WheelName;

        public void Init(PluginManager pluginManager)
        {
            Settings = this.ReadCommonSettings(SettingsKey, () => new LedSettings());
            var log = new PluginLog(Settings);
            log.Info($"Init – {(Environment.Is64BitProcess ? "x64" : "x86")}");

            _controller = new LedController(() => WheelFinder.Connect(log), Settings, log);
            _controller.Start();

            this.AttachDelegate("Connected", () => _controller.WheelName != null);
            this.AttachDelegate("Wheel", () => _controller.WheelName ?? "");
            this.AttachDelegate("Level", () => _controller.Level);
            this.AddAction("TestLeds", (manager, input) => TestLeds());
        }

        public void DataUpdate(PluginManager pluginManager, ref GameData data)
        {
            var d = data.NewData;
            _controller?.SetTarget(!data.GameRunning || d == null
                ? LedTarget.Off
                : LedLogic.Compute(d.Rpms,
                    d.CarSettings_MaxRPM > 0 ? d.CarSettings_MaxRPM : d.MaxRpm,
                    d.CarSettings_CurrentGearRedLineRPM,
                    d.CarSettings_RPMShiftLight1,
                    d.CarSettings_RPMShiftLight2));
        }

        public void End(PluginManager pluginManager)
        {
            this.SaveCommonSettings(SettingsKey, Settings);
            _controller?.Stop();
        }

        public Control GetWPFSettingsControl(PluginManager pluginManager) => new SettingsControl(this);

        public void TestLeds() => _controller?.StartTest();

        /// <summary>Five dots, like the LEDs on the wheel.</summary>
        private static ImageSource CreateIcon()
        {
            var group = new GeometryGroup();
            group.Children.Add(new RectangleGeometry(new System.Windows.Rect(0, 0, 24, 0.01)));
            for (int i = 0; i < 5; i++)
                group.Children.Add(new EllipseGeometry(new System.Windows.Point(2.4 + i * 4.8, 12), 1.9, 1.9));
            group.Children.Add(new RectangleGeometry(new System.Windows.Rect(0, 23.99, 24, 0.01)));
            var icon = new DrawingImage(new GeometryDrawing(Brushes.White, null, group));
            icon.Freeze();
            return icon;
        }

        private sealed class PluginLog : ILedLog
        {
            private static readonly ILog Log = LogManager.GetLogger(typeof(G923LedPlugin));
            private readonly LedSettings _settings;

            public PluginLog(LedSettings settings) { _settings = settings; }

            public void Info(string message) => Log.Info($"[{PluginTitle}] {message}");
            public void Warn(string message) => Log.Warn($"[{PluginTitle}] {message}");
            public void Diag(string message) { if (_settings.Diagnostics) Log.Info($"[{PluginTitle}] [DIAG] {message}"); }
        }
    }
}
