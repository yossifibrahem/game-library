# Cozy Game Launcher

Cozy Game Launcher is a local Windows desktop library for PC games. Milestone 1 adds a themed shelf and manual game launching. It works offline and needs no API keys.

## Build and run

Use Windows 10 or 11 x64 and the .NET 10 x64 SDK installed under `%USERPROFILE%\.dotnet`. Microsoft's [Windows SDK installation guide](https://learn.microsoft.com/en-us/dotnet/core/install/windows) includes per-user installation options.

From the repository root in PowerShell:

```powershell
$env:DOTNET_ROOT = Join-Path $env:USERPROFILE '.dotnet'
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$sdkExe = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
& $sdkExe --info
& $sdkExe tool restore
& $sdkExe build
& $sdkExe test
& $sdkExe run --project src/Launcher.App
```

The first build may need internet access to restore dependencies. The application stores its SQLite library at `%LOCALAPPDATA%\CozyLauncher\Library.db`.

## Try the launcher

1. Select **Add game** and choose an `.exe`, `.lnk` or `.bat`. A shortcut must point to a local executable or batch file. Review its resolved file and launch settings before saving.
2. Leave the working folder blank to start the game in the target file's folder. Use **Edit** to set arguments, choose a different folder, or request administrator privileges.
3. Select **Play**, double-click a game, or focus its shelf entry and press Enter. Batch files require confirmation on every launch. If a batch file's path contains a percent sign, move it to another folder or rename it before launching. Each game stays blocked while its directly launched process runs. You can launch other games during that time.
4. If the game file moved, select **Locate file** when prompted and save its new location. **Remove** takes the entry off your shelf and leaves the game files on your PC.
5. Use **Theme** to switch between Cream, Dusk, and Follow Windows.

## Artwork and metadata keys

Artwork and metadata settings arrive in milestone 3. When available, you can get a key from your [SteamGridDB API preferences](https://www.steamgriddb.com/profile/preferences/api) and request a key through the [RAWG API portal](https://rawg.io/apidocs).

## Typeface

The app bundles Nunito under the SIL Open Font License 1.1. The copyright notice and full license ship with the app and are included in the repository. [Nunito license](src/Launcher.App/Resources/Fonts/Nunito-OFL.txt)
