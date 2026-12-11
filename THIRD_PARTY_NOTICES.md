# Third-party notices

MACH1 Display Controller has no association with the hardware manufacturer.
Original Python references are not shipped with the application.

- .NET 10 / Windows Desktop runtime: MIT and third-party components; self-contained
  publish includes Microsoft's LICENSE.txt and ThirdPartyNotices.txt. Source:
  https://github.com/dotnet/runtime and https://github.com/dotnet/wpf.
- LibreHardwareMonitorLib 0.9.6: MPL-2.0, with third-party components in its NuGet
  dependency closure. Library is used unmodified. Source and license:
  https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6
  and https://www.mozilla.org/en-US/MPL/2.0/.
  The package includes low-level sensor/driver resources; opening real CPU sensors
  can require a kernel driver. This is opt-in and never done by tests/install.
- NVML: proprietary NVIDIA driver component, loaded from Windows System32.
  No NVIDIA DLL or driver is included. https://docs.nvidia.com/deploy/nvml-api/
- WiX Toolset: build-only installer tooling; MS-RL with portions and binaries
  under their upstream notices. https://github.com/wixtoolset/wix
- xUnit.net (Apache-2.0), Microsoft.NET.Test.Sdk (MIT) and xunit.runner.visualstudio
  (Apache-2.0): test-only, never bundled in the product.

Exact package closure and copied license texts accompany publication in licenses/.
See docs/DEPENDENCIES.md for license review and source offers. Do not strip these
notices when redistributing. This project does not distribute DeviceDriver.exe,
firmware, nvml.dll or a third-party USB driver installer.
