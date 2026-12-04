# ZuneCommon

Shared library for Zune's Dalamud plugins (MasterOfPuppets, MidiBard2).
It is consumed as a **git submodule** and built from source with the plugin. It is not published to NuGet.

## Contents

| Namespace | Folder | What |
|---|---|---|
| `ZuneCommon` | `/` | `ZuneCommonServices`: Dalamud services for the library's static helpers |
| `ZuneCommon.Hosting` | `Hosting/` | `PluginHost`, `IHostedService`, `IFrameworkTickable`, DI helpers (`AddDalamudServices`, `AddHostedSingleton`, ...) |
| `ZuneCommon.Ipc` | `Ipc/` | `IpcBus<TMessage, TType>`, `IIpcTransport` (TinyIpc on Windows, XivIpc on Linux/Wine), `IpcTransportFactory`, `IpcHandleAttribute`, `IpcSerializer` |
| `ZuneCommon.Ui` | `Ui/` | `WindowManager`, `ThemedWindow`, `Widget`/`WidgetManager` pages, `PageHeader`, `SidebarNav`, `ThemeManager`/`UiTheme`/`BuiltInThemes`, the `ImUi` component library, `Style` |

All UI types share the `ZuneCommon.Ui` namespace, so one `using` is enough.

## Using it in a plugin

1. Add the submodule at the repository root:
   ```sh
   git submodule add ../ZuneCommon.git ZuneCommon
   ```
   The relative URL resolves next to the plugin's own GitHub remote.
2. Reference the project from the plugin's `.csproj`:
   ```xml
   <!-- Override ZuneCommonDir to build against another checkout: -p:ZuneCommonDir=D:/workspace/ZuneCommon/ -->
   <PropertyGroup>
     <ZuneCommonDir Condition="'$(ZuneCommonDir)' == ''">$(MSBuildThisFileDirectory)..\ZuneCommon\</ZuneCommonDir>
   </PropertyGroup>
   <ItemGroup>
     <ProjectReference Include="$(ZuneCommonDir)ZuneCommon\ZuneCommon.csproj" />
   </ItemGroup>
   ```
   `TinyIpc`, `XivIpc`, `protobuf-net` and `Microsoft.Extensions.DependencyInjection.Abstractions` come in transitively. If the plugin also references them directly, keep the same versions.
3. In the plugin constructor:
   ```csharp
   ZuneCommonServices.Initialize(pluginInterface);
   ThemeManager.Initialize(config);                         // config implements IThemeStore
   var windows = new WindowManager(Name, config);           // config implements IDetachedPageStore
   var transport = IpcTransportFactory.CreateForHost("MyPlugin.IPC", log);
   var bus = new IpcBus<MyIpcMessage, MyIpcMessageType>(transport, log);
   bus.RegisterHandlers(ipcProvider);                       // methods marked [IpcHandle(MyIpcMessageType.X)]
   ```

Clone plugins with `git clone --recursive`. In an existing clone, run `git submodule update --init`.

## Workflow

- Change the library in the submodule folder of the plugin you are working on, or in a separate checkout using `-p:ZuneCommonDir=...`.
- Commit and push the library first. Then commit the updated submodule pointer in each plugin.
- A plugin pins a library commit. Updating the other plugin is a separate, deliberate `git submodule update --remote`.

## Rules for code in this library

- No dependency on any plugin: no `Plugin`, `Configuration`, `DalamudApi` or resources of a plugin. A plugin passes what the library needs through constructor parameters or small interfaces (`IThemeStore`, `IDetachedPageStore`).
- Classes with a constructor take Dalamud services as parameters (e.g. `IPluginLog`). Static helpers use `ZuneCommonServices`.
- No user-facing strings that need translation. Callers pass translated text (e.g. `Func<string>` titles).
- Breaking changes affect both plugins. Keep the API stable, or update both plugins in the same round.
- Code style: see `.editorconfig` (K&R braces, 4 spaces, LF). Everything in English.
- Dalamud SDK version: the same `Dalamud.NET.Sdk` as the plugins. Bump the library first.
