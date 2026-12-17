# Game Plugin

The BepInEx 5 Unity Mono plugin hosts the in-game chat UI and integrates the
local Companion with *The NOexistenceN of Lilith*.

## Runtime responsibilities

- Resolve `Archive.Instance.playerName` for each model request.
- Display the Unity uGUI/TMP compact and expanded chat views.
- Restore session history and seed clicked autonomous dialogue lines.
- Show model replies above Lilith without replacing native dialogue behavior.
- Start and stop the bundled Companion process with the game.
- Read allowlisted SMTC music sessions through the media bridge.
- Reuse the game's `MusicListeningBehavior` loop and exit lifecycle.
- Launch QQ Music or NetEase Cloud Music from the character interaction menu.
- Apply player-name changes through the game's native `TraySettingModel` API.

Browser media is excluded from music activation. Model responses are limited
to fixed text/emotion/animation fields and cannot execute arbitrary commands.

## Development build

Use the .NET 8 SDK and a local Steam install with `Lilith_Data/Managed/Assembly-CSharp.dll`
(tested with build 27442800). Extract [BepInEx 5.4.23.6 win x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)
into `vendor/bepinex-5.4.23.6` and add [its LICENSE](https://github.com/BepInEx/BepInEx/blob/v5.4.23.6/LICENSE)
there. The ZIP SHA-256 is `6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755`.
Krafs.Publicizer exposes private members in a build-time reference only.

```powershell
dotnet build LilithMod.csproj -c Release -p:GameDir='full game directory'
```

Do not commit the game assemblies, local logs or
runtime configuration. Public bundles are produced only through
`scripts/build-bundle.ps1`.

For the Windows bundle, put the .NET 8 SDK in `vendor/dotnet-sdk` and install Node 24 with its LICENSE.
Copy the DLLs listed in `packaging/mono-win32.sha256` from the Unity 2021.3.45f1 Windows editor's
`Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32` to `vendor/unityjit-win32`.
Save the [Mono license](https://github.com/mono/mono/blob/main/LICENSE) at `vendor/mono-license.txt`.
The build verifies each DLL hash. Linux corlibs can fail on Windows with a missing System.Native.
Doorstop loads the full Mono libraries and Json.NET from `BepInEx/mono` before the game's stripped assemblies.
Keep `HideManagerGameObject = true` or the manager can be destroyed before the first Update.
Run `tests/bundle-smoke.ps1 -BundleDirectory <extracted bundle>` and `tests/local-update.ps1 -PackageZip <zip>`.
For a live check, look for chat initialization, history and tray entries in `BepInEx/LogOutput.log`
and check Unity's Player.log for exceptions. The game strips Unity log forwarding.
