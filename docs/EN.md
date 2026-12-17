# VioLink 1.0.5 for Windows

This release identifies Switch Pro, Xbox, DualSense, DualShock 4 and Joy-Con families by hardware ID or Bluetooth name. Unidentified gamepads get a neutral purple illustration. Use **… → Imagen del dispositivo** to select a model or import a PNG or JPEG for a single accessory. Click **Guardar cambios** to save, or choose **Automática** to restore detection. VioLink stores local copies of imported images alongside preferences.

A Spanish-language desktop app for discovering, pairing and managing Bluetooth accessories. Windows x64 build 19041 or later, .NET Framework 4.8 and a Bluetooth adapter are required. Binaries are unsigned.

Run **VioLink-Setup.exe** to install for your account, or launch the standalone **VioLink.exe**. The top switch controls the PC radio. **Añadir dispositivo** starts discovery and **Vincular** requests pairing. Select a saved accessory to use its individual **Conexión** switch. The star pins favorites. The three-dot menu manages local names, artwork, optional reconnect and unpairing. Right-click the tray icon for quick actions or **Salir** to quit.

A connection request cannot wake a powered-off controller. Press the Xbox button to wake it. Windows may retain some connections. Extended LE disconnection is enabled only on the verified Windows Bluetooth driver build. Battery values depend on the hardware. Disconnected readings are labeled as cached.

Run `./build.ps1 -Test` and `./build.ps1` using PowerShell 7, Visual Studio Build Tools with Roslyn and a Windows SDK. The installer uses a hash-checked copy of WiX. See [the main guide](../README.md) for details.
