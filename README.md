# Cozy Game Launcher

Cozy Game Launcher is a local Windows desktop library for PC games. Browse in a resizable cover grid or a list, organize your games, and launch them from your shelf. The library works offline without API keys.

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

1. Select **Add game** or drop one or more `.exe`, `.lnk` or `.bat` files onto the window. A shortcut must point to a local executable or batch file. For multiple files, review the titles and resolved paths before adding the selected games.
2. Use **Search** to find titles, genres and tags. **Filters** narrows the current section by genres, tags and status. **Grid**, **List**, cover size and sorting are remembered between sessions.
3. Use the heart button to mark a favorite. Open **Details** to see the game page, then select **Edit game** for metadata, genres, tags, artwork and launch settings. You can add local PNG, JPEG and BMP files. The launcher stores its own copies under `%LOCALAPPDATA%\CozyLauncher\Artwork`.
4. Choose **Hide game** from Details or the item's context menu. Open **Hidden** to find it and choose **Unhide game**. **Remove** takes the entry off your shelf and leaves the game files on your PC.
5. Select **Play**, double-click a game, or focus its shelf entry and press Enter. A blank working folder uses the target file's folder. Batch files require confirmation on every launch and their paths must be free of percent signs. Each game stays blocked while its directly launched process runs, and other games remain available.
6. If a game file moved, select **Locate file** when prompted and save its new location. Use **Theme** to switch between Cream, Dusk, and Follow Windows.

## Artwork and metadata keys

Online artwork and metadata arrive in milestone 3. When available, you can get a key from your [SteamGridDB API preferences](https://www.steamgriddb.com/profile/preferences/api) and request a key through the [RAWG API portal](https://rawg.io/apidocs).

## Typeface

The app bundles Nunito under the SIL Open Font License 1.1. The copyright notice and full license ship with the app and are included in the repository. [Nunito license](src/Launcher.App/Resources/Fonts/Nunito-OFL.txt)
