using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace G923LedPlugin
{
    /// <summary>Options shown in the plugin panel and stored by SimHub.</summary>
    public class LedSettings : INotifyPropertyChanged
    {
        private bool _enabled = true;
        private bool _blinkAtRedline = true;
        private int _blinkIntervalMs = 100;
        private bool _diagnostics;

        public event PropertyChangedEventHandler PropertyChanged;

        public bool Enabled { get => _enabled; set { _enabled = value; Changed(); } }
        public bool BlinkAtRedline { get => _blinkAtRedline; set { _blinkAtRedline = value; Changed(); } }
        /// <summary>Length of one blink phase (on or off).</summary>
        public int BlinkIntervalMs { get => _blinkIntervalMs; set { _blinkIntervalMs = value; Changed(); } }
        public bool Diagnostics { get => _diagnostics; set { _diagnostics = value; Changed(); } }

        private void Changed([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
