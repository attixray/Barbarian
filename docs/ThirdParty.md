# Third-party components

Barbarian 1.0.0 is a self-contained Windows x64 desktop application. The installer and portable ZIP include the .NET runtime, the application license in `LICENSE` and notices for the bundled libraries.

| Component | Purpose | Notices |
| --- | --- | --- |
| .NET 10 and Windows Desktop runtime | Application runtime and Windows notification-area integration | Runtime pack notices under `licenses` in the publish directory. |
| Avalonia 11.3.23 | Windowing, controls, rendering and accessibility | [Avalonia](licenses/Avalonia.txt), [MicroCom](licenses/MicroCom.txt), [Tmds.DBus](licenses/TmdsDBus.txt), plus ANGLE, SkiaSharp and HarfBuzzSharp notices collected during packaging. |
| YamlDotNet 18.1.0 | Parse the active worktree's Suite manifest | [YamlDotNet](licenses/YamlDotNet.txt). |
| Velopack 1.2.161 | Windows installer, update checks, packages and restarts | [Velopack](licenses/Velopack.txt). |

The NuGet dependency versions supplied to the runtime are recorded in `Barbarian.deps.json`. The packaging script collects notices supplied in restored packages and includes the upstream licenses above.

Git, bari, Visual Studio, configured Git clients, the Suite checkout and its product binaries are supplied separately by the developer.
