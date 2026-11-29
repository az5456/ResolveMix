# ResolveMix

Custom keyboard shortcuts for selected buttons on the DaVinci Resolve Speed Editor, with native Resolve control for the remaining buttons and the jog wheel.

> **Experimental software.** ResolveMix has not been extensively tested. Use it at your own risk.

ResolveMix consists of a Windows application and a device-specific USB HID filter. For example, mapping `CAM1 = F13` makes Resolve receive F13 when CAM1 is pressed. The filter removes CAM1 from the native button report, so its original camera action is suppressed. All buttons without custom mapping keep their full native function in DaVinci Resolve.

Windows Test Mode must remain enabled while using the included test-signed driver. This relaxes Windows’ system-wide driver-signature checks and may increase security risks.

## Download and install

Download [ResolveMix V1.0 English](downloads/ResolveMix-V1.0-ENG.zip) and extract the entire folder.

1. Read [the installation guide](docs/Installation.txt).
2. Enable Windows Test Mode and restart Windows.
3. Close Resolve and all remappers, then run `Install-driver.cmd` as administrator.
4. Open Resolve and launch `ResolveMix.exe`.
5. Enter keyboard shortcuts in the table and click **Enable mappings**.

Blank shortcut fields retain the native Resolve functions. Click **Disable mappings** or close the application to stop remapping. If the filter denies access, the application offers **Run as administrator**.

The included test configuration assigns A to CAM7, S to CAM8, F11 to FULL VIEW and B to RIPPLE OVERWRITE. You can edit these assignments in the application.

## Requirements and tested configuration

- Windows x64, build 19041 or later.
- A Speed Editor connected by USB.
- DaVinci Resolve installed.
- Administrator access for driver installation.
- Windows Test Mode enabled for this locally test-signed driver.

The filter and mappings were tested with a real Speed Editor on Windows 10 22H2 and Resolve 20.0.0.49. The English interface was checked for rendering and profile save/reload. Other PCs, Windows 11, Bluetooth and multiple connected Speed Editors have not been validated.

## Test signing

The included driver uses a local test certificate valid until **27 November 2076**. Its thumbprint is `62E1077D420C93649AF8A2636583EC0AD1267E45`.

Windows Test Mode allows locally test-signed kernel drivers system-wide and displays a desktop watermark. Administrator confirmation during installation also imports the included certificate into the machine's Trusted Root and Trusted Publishers stores. Read the installation guide before making these changes.

The application's graphical interface uses the same filter and signing requirements. The long certificate lifetime does not guarantee compatibility with future Windows releases.

## Remove ResolveMix

Follow [the uninstallation guide](docs/Uninstallation.txt).

Close Resolve and ResolveMix, then run `Remove-driver.cmd` as administrator. It discovers this project's installed extension packages and asks for confirmation before removing them. Restart Windows and check the Speed Editor's native functions. If Test Mode was enabled only for ResolveMix, disable it and restart again as described in the guide.

The guide also covers removing the imported certificates, application files and any shortcuts you added in Resolve.

## How it works

Resolve opens the physical Speed Editor through Windows' HID stack. The filter intercepts completed button reports for Resolve's process and removes selected button codes. Other codes and report types continue through the device path.

The application configures the filter and receives the captured button state transitions through a separate control channel. It sends the assigned Windows keyboard events while Resolve is in the foreground. Resolve manages device authentication, jog modes and LEDs.

The current filter targets `HID\VID_1EDB&PID_DA0E&MI_02` and provides one exclusive control channel.

## Source and builds

- `src/` contains the shared C# engine, filter client and English interface.
- `driver/` contains the KMDF filter, INF project and report-processing test.
- `tools/` contains the local test-signing helper.
- `package/Final V1.0 ENG/` contains the ready-to-use distribution.
- `downloads/` contains the same distribution as a ZIP.
- `docs/` contains the English installation and removal guides.

Run `build-app.cmd` from a Windows command prompt. It uses the .NET Framework C# compiler supplied with Windows, builds the application and console client in `build/`, and runs the client's mapping self-test.

For the driver, use an EWDK build environment with the matching Windows SDK and WDK. The tested kit was EWDK **26100.6584** with Visual Studio 2022 Build Tools. From its configured command prompt, run

```bat
msbuild driver\ResolveMix.vcxproj /p:Configuration=Release /p:Platform=x64 /p:SignMode=Off /p:DriverCatalog_Enable=false /p:Inf2CatUseLocalTime=true
```

This produces an unsigned driver package. The disabled DriverCatalog step avoids an EWDK assembly-loading error encountered on the development PC. Inf2Cat still generates and checks the catalog.

The standalone report test is `driver/ReportTest.c`. Compile it with the EWDK C compiler and appropriate user-mode CRT headers/libraries, then execute it. It checks simultaneous native and remapped keys, high-byte key codes and key release reports.

To create a new locally test-signed package, run the helper from an administrator Windows PowerShell with the EWDK mounted. Replace F: with the actual mounted drive letter.

```powershell
.\tools\Sign-TestPackage.ps1 -EwdkDrive F: -InputFolder ..\driver\x64\Release\ResolveMix -OutputFolder ..\build\test-signed
```

The helper creates a new 50-year test certificate and signs the SYS and catalog. Use a fresh output directory. The output has a new certificate thumbprint, so update the installation package and uninstallation instructions when distributing it. Private signing keys are deleted by the helper after signing.

## AI-assisted development

ResolveMix was developed with substantial assistance from OpenAI ChatGPT/Codex, building on the open-source projects credited below. Requirements and hardware testing were provided by the project owner.

## License and acknowledgements

ResolveMix builds on [Speed Editor Key Remapper for Windows](https://github.com/zabique/speed-editor-key-remapper). The shared C# engine (`src/Core.cs`) and application icon (`src/app.ico`) are reused unchanged from that Apache-2.0 project. ResolveMix adds the USB filter, the filter client and its graphical interface for remapping selected buttons while Resolve retains native control of the device.

The original copyright and attribution notices are retained. See [LICENSE](LICENSE) and [NOTICE](NOTICE).

The Speed Editor authentication code derives from [smunaut/blackmagic-misc](https://github.com/smunaut/blackmagic-misc). Button and lamp definitions were cross-checked against [Julusian/node-blackmagic-controller](https://github.com/Julusian/node-blackmagic-controller).

DaVinci Resolve and Speed Editor are Blackmagic Design trademarks. This project is independently developed.

