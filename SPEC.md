# Cozy Game Launcher: Build Spec

## Goal
Build a Windows desktop app in C# that keeps my PC games in one colorful, cozy library, launches them, and fills in artwork and game info from SteamGridDB and RAWG.

## Context
- This is a new project in an empty folder.
- One user, running locally on Windows 10/11 (x64).
- I add games myself, from files or folders on my PC.

## Tech stack
- .NET 10 (LTS), WPF, MVVM with CommunityToolkit.Mvvm
- Microsoft.Extensions.DependencyInjection and IHttpClientFactory
- SQLite with EF Core and migrations
- xUnit for tests
- Projects: `src/Launcher.App` (UI), `src/Launcher.Core` (models, services, providers), `tests/Launcher.Tests`
- Ask me before adding other NuGet packages.

## Features (version 1)

### Add games
- Pick an `.exe`, `.lnk` or `.bat`, or drag and drop it onto the window.
- Scan a folder I choose. Show what was found with checkboxes before importing. Skip uninstallers, redistributables and crash handlers.
- Detect duplicates.

### Launch games
- Play button, double-click or Enter.
- Per game: launch arguments, working folder, run as administrator. A blank working folder uses the target file's containing folder.
- If the file is missing, say so clearly and offer a "Locate file" button.
- Track playtime and last played. Some games start through a small launcher that exits at once, so track the whole process tree, and let me set a process name to watch as a fallback.
- Block another launch of the same game while it is running. Other games can still be launched.

### Library
- Cover grid with adjustable size, plus a list view.
- Instant search. Sort by name, last played, playtime or date added.
- Filter by genre, tag, favorite and status (Backlog, Playing, Finished, Dropped).
- Favorites, custom collections, hidden games.
- Game page: hero banner, logo, description, release date, developer, genres, screenshots, playtime and a large Play button.

### Artwork and game info
- When I add a game, search using a cleaned-up file or folder name. Show matches with release year so I can pick. Never apply a doubtful match silently.
- RAWG: description, release date, developers, publishers, genres, screenshots.
- SteamGridDB: portrait cover, wide banner, hero, logo, icon. Show a picker with several choices.
- Let me use my own images and edit any field by hand.
- "Refresh info" must not overwrite fields I edited.

### Settings
- API key fields, each with a "Test" button and a link to where I get the key.
- Theme: Light, Dark, or Follow Windows.
- Export and import a library backup.

## Later (do not build yet, but don't block them)
- Controller support and a full-screen couch mode
- Emulator profiles and ROM folders
- System tray with recently played games
- Playtime statistics page
- "Pick a game for me" button

## Look and feel
- Warm, playful and uncluttered. Large cover art, rounded corners (12 to 16 px), soft shadows, generous spacing, a gentle hover lift (150 to 200 ms).
- Nunito font if you can bundle it, otherwise Segoe UI.
- Write our own theme ResourceDictionaries and use DynamicResource so themes switch instantly. Don't depend on WPF's experimental ThemeMode API.
- Friendly empty states, such as "Your shelf is empty. Add your first game."
- Placeholders while images load.
- Full keyboard navigation. Layout stays correct from 100% to 200% display scaling.

| Token | Light ("Cream") | Dark ("Dusk") |
|---|---|---|
| Background | #FFF6EC | #1F1B2E |
| Surface (cards) | #FFFFFF | #2B2640 |
| Text | #3A2E39 | #F4EDE4 |
| Accent (coral) | #FF7A66 | #FF8C7A |
| Text on accent | #2B1B1F | #2B1B1F |
| Teal | #3FB8AF | #5FD3C8 |
| Sunflower | #FFC857 | #FFD37A |
| Lavender | #A78BFA | #B9A2FF |

Use the teal, sunflower and lavender colors for tags, status chips and highlights, not for small text on light backgrounds.

## APIs
- SteamGridDB API v2: `https://www.steamgriddb.com/api/v2`, header `Authorization: Bearer <key>`.
- RAWG: `https://api.rawg.io/api`, key passed as the `key` query parameter.
- Check the current official docs before writing each client. Don't guess endpoints or field names. If you can't reach the docs, tell me.
- Put providers behind interfaces (`IMetadataProvider`, `IArtworkProvider`) so more can be added.
- RAWG's terms require attribution: every screen showing RAWG data or images needs a visible, clickable link to rawg.io.
- Handle timeouts and 401, 404 and 429 responses. Retry with backoff.
- Cache results and save images to disk. Request only what is needed for my games.

## Constraints
- No store platform integration (Steam, Epic, GOG or others): no library import, logins, store links or launcher protocols such as `steam://`. SteamGridDB is allowed because it is only used as an art database.
- No accounts, telemetry or cloud features.
- The app must work offline and without API keys, using manual entry.
- Encrypt API keys with Windows DPAPI. Never log or commit them.
- Store data in `%LOCALAPPDATA%\CozyLauncher`.
- Keep the UI responsive: network, folder scanning and image decoding run off the UI thread. Scrolling must stay smooth with 1,000 games.
- Removing a game from the library never deletes its files.

## How to work
First create `AGENTS.md` containing the build and test commands and the Constraints above. Then work one milestone at a time:

1. App shell, both themes, bundled Nunito and its license, file-picker import, and launching. Document the user-local SDK commands in AGENTS.md and README.md.
2. Library grid and list, drag-and-drop, search, filters, game page, manually editable genres and tags, and sorting by name, last played, or date added.
3. Settings, RAWG and SteamGridDB, match and artwork pickers.
4. Folder scan, playtime tracking and sorting, and collections.
5. Polish, backup, publishing.

After each milestone: build, run the tests, tell me how to try it, say what you did and did not verify by running the app, then wait for my approval. After approval, make one local Git commit for the milestone.

## Done when
- `dotnet build` has no errors or warnings and `dotnet test` passes.
- Tests cover launch logic, name cleanup, duplicate detection, and both API clients using fake HTTP responses (no real keys).
- `dotnet publish src/Launcher.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` produces a working `.exe`.
- `README.md` explains how to get the API keys, build and run.
