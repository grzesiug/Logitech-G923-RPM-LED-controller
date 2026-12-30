using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace G923LedPlugin
{
    public partial class SettingsControl : UserControl
    {
        private readonly G923LedPlugin _plugin;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        public SettingsControl(G923LedPlugin plugin)
        {
            _plugin = plugin;
            InitializeComponent();
            DataContext = plugin.Settings;

            _timer.Tick += (s, e) => ShowStatus();
            Loaded += (s, e) => { ShowStatus(); _timer.Start(); };
            Unloaded += (s, e) => _timer.Stop();
        }

        private void ShowStatus()
        {
            string name = _plugin.WheelName;
            TestButton.IsEnabled = name != null;
            StatusText.Text = name != null
                ? "Connected: " + name
                : "No wheel found. Check the USB cable and close Logitech G HUB. The plugin keeps looking for the wheel.";
        }

        private void Test_Click(object sender, RoutedEventArgs e) => _plugin.TestLeds();
    }
}
