# ZuneCommon

Shared library for Zune's Dalamud plugins (MasterOfPuppets, MidiBard2).
It is consumed as a **git submodule** and built from source with the plugin. It is not published to NuGet.

## Contents

| Namespace | Folder | What |
|---|---|---|
| `ZuneCommon` | `/` | `ZuneCommonServices`: Dalamud services for the library's static helpers |
| `ZuneCommon.Hosting` | `Hosting/` | `PluginHost`, `IHostedService`, `IFrameworkTickable`, DI helpers (`AddDalamudServices`, `AddHostedSingleton`, ...) |
| `ZuneCommon.Ipc` | `Ipc/` | `IpcBus<TMessage, TType>`, `IIpcTransport` (TinyIpc on Windows, XivIpc on Linux/Wine), `IpcTransportFactory`, `IpcHandleAttribute`, `IpcSerializer` |
| `ZuneCommon.Game` | `Game/` | `Chat` (send chat/commands through FFXIVClientStructs: `SendMessage` queues to the next tick from any thread, `SendMessageNow` runs on the framework thread; `Print`/`PrintError` to the local log with a colored prefix), `ChatLinks` (clickable links in printed messages), `ChatCommandRouter` (chat messages → command handlers) |
| `ZuneCommon.Extensions` | `Extensions/` | General extensions (List, String, Enumerable, Json, Dictionary, Comparable, ...) and Dalamud ones (`XivChatType`, `IGameObject`, `ITextureProvider`, `SeString`, `ImVector`) |
| `ZuneCommon.Util` | `Util/` | `Coroutine` (run on framework ticks, wait for conditions), `WindowsApi` (open files/folders/links, user32/dwmapi interop, monitors), `JsonFile` (atomic JSON/text saves, shared reads) |
| `ZuneCommon.Commands` | `Commands/` | `SubcommandRegistry` / `Subcommand` / `CommandContext` ("/plugin <subcommand>" with aliases, argument checks, nested subcommands, built-in help; plugin help entries as metadata), `SlashCommands` (register/remove slash commands) |
| `ZuneCommon.Web` | `Web/` | `HttpServer` (HTTP/1.1 on a `TcpListener`, loopback by default, no http.sys), `HttpRouter` (`Map`/`MapPrefix`/`MapAssets`/`MapWebSocket`, routers mount under each other), `BearerTokenAuthorizer`, `HttpResponse`/`HttpException`, `EmbeddedWebAssets`, `ActiveClientTracker`, `TunnelService` (cloudflared/ngrok process exposing the local server); `Web/WebSockets`: `WebSocketSession` (queued single-writer sends, text and binary), `WebSocketHub` (connections of a route, broadcast), `ReconnectingWebSocketClient` |
| `ZuneCommon.Ui` | `Ui/` | `WindowManager`, `ThemedWindow`, `Widget`/`WidgetManager` pages, `PageHeader`, `SidebarNav`, `ThemeManager`/`UiTheme`/`BuiltInThemes`, the `ImUi` component library, `Style`, `FileDialogService` (shared ImGui file dialog with pinned folders), `ImUi.Keyboard`/`KeyboardLayouts` (clickable on-screen keyboard; the caller picks the label, color, tooltip and highlight of each key), `GameKeyCapture` (keys for a focused window: read before the game and kept from it, since Dalamud gives ImGui the letter keys only during text input; `Pressed` with repeat, `IsDown`, `KeyChanged`), `RemoteControlUi` (status icon, endpoints table, token field and tunnel command editor of a remote control settings page), `IconPickerDialogWindow` (searchable game icon picker with categories; register it as a window and call `Open(initialIcon, callback)`; the icon index is built in the background the first time it opens) |

All UI types share the `ZuneCommon.Ui` namespace, so one `using` is enough.

## Using it in a plugin

1. Add the submodule at the repository root:
   ```sh
   git submodule add ../ZuneCommon.git ZuneCommon
   ```
   The relative URL resolves next to the plugin's own GitHub remote.
2. Reference the project from the plugin's `.csproj`:
   ```xml
   <!-- Submodule at <repo>/ZuneCommon; without it, falls back to a sibling checkout (<workspace>/ZuneCommon)
        with a build warning. Override ZuneCommonDir to use another checkout: -p:ZuneCommonDir=D:/workspace/ZuneCommon/
        (XML comments cannot contain a double dash, so do not write submodule flags here) -->
   <PropertyGroup>
     <ZuneCommonDir Condition="'$(ZuneCommonDir)' == '' and Exists('$(MSBuildThisFileDirectory)..\ZuneCommon\ZuneCommon\ZuneCommon.csproj')">$(MSBuildThisFileDirectory)..\ZuneCommon\</ZuneCommonDir>
     <ZuneCommonFallback Condition="'$(ZuneCommonDir)' == ''">true</ZuneCommonFallback>
     <ZuneCommonDir Condition="'$(ZuneCommonDir)' == ''">$(MSBuildThisFileDirectory)..\..\ZuneCommon\</ZuneCommonDir>
   </PropertyGroup>
   <ItemGroup>
     <ProjectReference Include="$(ZuneCommonDir)ZuneCommon\ZuneCommon.csproj" />
   </ItemGroup>
   <Target Name="WarnZuneCommonFallback" BeforeTargets="Build" Condition="'$(ZuneCommonFallback)' == 'true'">
     <Warning Text="ZuneCommon submodule not found; building against the sibling checkout $(ZuneCommonDir)." />
   </Target>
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
- Moving code here: delete the plugin's copy in the same change. Two public extension methods with the same
  signature in imported namespaces make every call ambiguous.
- Types stored in a plugin configuration (e.g. `UiTheme`) can move here safely: Dalamud loads configs without
  type-name handling, so the old `"$type"` assembly names are ignored. Never read a config with
  `TypeNameHandling` other than `None`, and declare config properties with the concrete type they hold.
- No user-facing strings that need translation. Callers pass translated text (e.g. `Func<string>` titles).
- Breaking changes affect both plugins. Keep the API stable, or update both plugins in the same round.
- Code style: see `.editorconfig` (K&R braces, 4 spaces, LF). Everything in English.
- Dalamud SDK version: the same `Dalamud.NET.Sdk` as the plugins. Bump the library first.
