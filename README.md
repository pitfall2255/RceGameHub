# RCE Game Hub

An unofficial Windows fan app for the games [Real Civil Engineer](https://www.youtube.com/@RealCivilEngineerGaming) plays on YouTube. Not made by or connected to Real Civil Engineer.

## Download

Get the latest version from the [releases page](https://github.com/pitfall2255/RceGameHub/releases/latest):

- `RceGameHub-Setup-x.y.z.exe`: installer, no administrator rights needed
- `RceGameHub.exe`: the app as a single file, no installation

Requires 64-bit Windows 10 or 11.

The files are not code-signed, so Windows SmartScreen may show a warning the first time you run them.

## What it does

- **Games**: all games from `games.json`, plus games the app finds in the video feed by itself. With cover, price, discount, playtime and a Play button if the game is installed (Steam or Epic).
- **Videos**: the latest videos, each linked to its game. A click opens YouTube.
- **News**: Steam announcements for those games.
- **Links**: his channels, community and shop.

The app is available in English and Dutch and follows the Windows language.

## How a video is linked to a game

RCE puts the game as a hashtag under every video (`#dirttown`). The app:

1. looks up the hashtag in the known games (`Key` and `Aliases`);
2. otherwise finds the separate words in the title or description ("Dirt Town") and searches Steam for that name. Only an exact name counts;
3. adds the game without a Steam page if it isn't there, and searches again after three days.

If a video ends up with the wrong game, add the game with the right hashtag to `games.json`.

## Sources

Everything works without a key or account: YouTube RSS (`feeds/videos.xml`), Steam `storesearch`, `IStoreBrowseService/GetItems` and `ISteamNews`.

The YouTube feed only contains the latest 15 videos. The app remembers what it has seen, so the list grows over time. Games with a `Playlist` in `games.json` also get up to 15 older episodes.

## Building

C# WPF on .NET 10.

```powershell
dotnet publish -c Release -o publish
```

Installer (Inno Setup 6, per user, no administrator rights), after publishing:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\RceGameHub.iss
```

The version number comes from `<Version>` in the csproj; raise it for every release.

Data is stored in `%APPDATA%\RceGameHub` (`state.json`, `img`, `fouten.log`). Use `--lang=nl` or `--lang=en` to test a language. Set the environment variable `RCEGAMEHUB_DATA` to use a different data folder. To add a language, add `Lang\xx.txt`.
