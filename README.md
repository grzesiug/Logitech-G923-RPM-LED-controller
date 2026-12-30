# 🚀 Features

✅ **Automatic interface detection** – the plugin finds the interface of your wheel that controls the LEDs. Works with the **PlayStation/PC** and **Xbox/PC** versions of the Logitech G923, and should also work with the **G29**, which uses the same LED protocol as the PlayStation version.

✅ **Native SimHub integration** – the LEDs follow SimHub's own redline and shift light settings, per car and per gear.

✅ **Real-time RPM LEDs** – LEDs react instantly to engine RPM data provided by SimHub.

✅ **Plugin panel** – connection status, LED test button, blink settings and optional diagnostics.

✅ **Zero configuration** – simply install the required files, close Logitech G HUB, and launch SimHub.

✅ **Game agnostic** – works with every title that provides RPM data to SimHub, including Assetto Corsa, Assetto Corsa Competizione, iRacing, BeamNG.drive, Forza Motorsport, Euro Truck Simulator 2, and many others.

---

# 🎥 Videos

**Setup tutorial** – download, installation, LED test and BeamNG.drive configuration, step by step:

[![Setup tutorial on YouTube](https://img.youtube.com/vi/AYazpBDb64M/hqdefault.jpg)](https://www.youtube.com/watch?v=AYazpBDb64M)

🇵🇱 [Instrukcja po polsku](https://www.youtube.com/watch?v=IbgBhvqOUmo)

**The plugin in action:**

[![Watch on YouTube](https://img.youtube.com/vi/9YcS7Mn_sfI/hqdefault.jpg)](https://www.youtube.com/watch?v=9YcS7Mn_sfI)

---

# 📥 Download

Download the zip file from the [latest release](https://github.com/grzesiug/Logitech-G923-RPM-LED-controller/releases/latest) and unpack it. It contains the required files:

* **G923LedPlugin.dll**
* **HidSharp.dll**

---

# 🔧 Installation

Prefer video? Watch the [setup tutorial](https://www.youtube.com/watch?v=AYazpBDb64M) ([po polsku](https://www.youtube.com/watch?v=IbgBhvqOUmo)).

### 1. Locate your SimHub folder

Default location:

`C:\Program Files (x86)\SimHub\`

### 2. Copy the required files

Copy the following files into the SimHub installation folder:

* `G923LedPlugin.dll`
* `HidSharp.dll`

### 3. Prepare your wheel

* Connect your Logitech G923 wheel to your PC.
* Start Logitech G HUB once and wait for wheel calibration to complete.
* Close G HUB completely (right-click the tray icon → **Quit**).

⚠️ Ensure that no `lghub.exe`, `lghub_agent.exe`, or related Logitech processes remain running in Task Manager.

### 4. Launch SimHub

Run SimHub normally. If you encounter permission-related issues, try running it as Administrator.

### 5. Enable the plugin

* In SimHub, click **Add/remove features** (bottom left)
* Search for **G923**
* Turn on **G923 LED Plugin** and **Show in left main menu**, then click **OK**
* Open the **G923 LED** page and click **Test LEDs**

The LEDs will activate automatically when telemetry data is received from a supported game.

---

# 🎮 How It Works

The plugin reads RPM data directly from SimHub and controls the five RPM LEDs built into the Logitech G923 wheel.

LED behavior follows the settings of the current car in SimHub:

* The LEDs light up one by one through the **shift light 1** and **shift light 2** ranges.
* At the **redline** (including per-gear redlines) all LEDs blink.
* If SimHub has no redline for the car, the LEDs run from 65% to 95% of the maximum RPM.

If the wheel is unplugged, the plugin reconnects on its own.

---

# ⚙️ Configuration

RPM ranges are configured in SimHub:

**Settings → Car settings → Redline and shift lights**

<img width="1187" height="578" alt="settings" src="https://github.com/user-attachments/assets/47bbe08e-df7c-4c8f-8412-8ecdb5482856" />

The **G923 LED** page in the SimHub left menu contains the plugin's own options:

* **Test LEDs** – lights the LEDs one by one and then blinks, without a game running.
* **Show RPM on the wheel LEDs** – turns the LEDs on or off.
* **Blink at redline** and **Blink interval** – on Xbox/PC wheels the interval is at least 200 ms to protect force feedback.
* **Write detailed diagnostics to the SimHub log** – turn this on before reporting a problem.

LED brightness cannot be changed.


---

# 🐛 Troubleshooting

### 🔌 LEDs do not respond

* Open the **G923 LED** page in SimHub: it shows whether the wheel is connected. Try **Test LEDs**.
* Verify that SimHub is receiving RPM telemetry from the game.
* Ensure the plugin is enabled in SimHub.
* Make sure `HidSharp.dll` is present in the SimHub folder.
* Completely close Logitech G HUB before starting SimHub.

### 🔒 Access denied or communication errors

* Run SimHub as Administrator.
* Reconnect the wheel.
* Try a different USB port (USB 2.0 ports are often the most reliable).

### 🎮 Plugin works in some games but not others

The plugin depends on RPM data supplied by SimHub.

Check whether the RPM gauge in SimHub updates while the game is running. Some games require additional telemetry, shared memory, or UDP settings to be enabled.

### 🧪 Plugin stopped working after a Windows update

* Re-copy `HidSharp.dll` into the SimHub folder.
* Reinstall the Logitech G923 drivers.
* Disconnect and reconnect the wheel.

---

# 🛠️ Building

Requires the .NET SDK and an installed SimHub.

```
dotnet build G923LedPlugin.csproj -c Release
dotnet test tests/G923LedPlugin.Tests.csproj
```

If SimHub is not in the default folder, add `-p:SimHubPath="D:\SimHub"` to the build command.

---

# 📝 License

This project is licensed under the [MIT License](LICENSE).

You are free to use, modify, and distribute the software under the terms of the license.

---

# 🤝 Acknowledgements

* SimHub – the excellent sim racing dashboard and telemetry platform.
* HidSharp – .NET HID communication library.
* Logitech – for the G923 racing wheel.

---

# 💬 Support & Feedback

For bug reports, feature requests, or suggestions, please open an issue on GitHub.

Pull requests are welcome.

Happy racing! 🏁
