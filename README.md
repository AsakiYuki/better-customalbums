# BetterCustomAlbums

A [MelonLoader](https://github.com/LavaGang/MelonLoader) mod for Muse Dash that adds two things to
CustomAlbums:

- **Download charts inside the game.** Search [mdmc.moe](https://mdmc.moe), listen to a demo, and download.
- **No restarts.** A chart you add, change or delete in `Custom_Albums` shows up in the running game within a few
  seconds.

![Searching mdmc.moe inside the game](docs/browser.png)

![The button on the song list](docs/song-list.png)

## Install

You need Muse Dash with MelonLoader 0.6.1 and **CustomAlbums 4.2.0**.

1. Download `BetterCustomAlbums.dll` from [Releases](https://github.com/AsakiYuki/better-customalbums/releases), or [build](#build) it.
2. Put it in the game's `Mods` folder, next to `CustomAlbums.dll`.

## Use

Click **DOWNLOAD SONGS** on the song list, or press **F8** in any menu.

| Key | Action |
| --- | --- |
| Type, then Enter | Search by title, artist or charter |
| Ctrl+V | Paste |
| Ctrl+Backspace | Delete everything before the cursor |
| Esc or F8 | Close |

**Sort** and **Level** change with each click. **Play** on a cover plays the demo.

To add charts yourself, put any of these in `Custom_Albums` while the game runs:

- an `.mdm` file
- a folder with an `info.json`
- an `.mdp` pack

To use another key, close the game and change `BrowserHotkey` in `UserData/MelonPreferences.cfg`.

## Build

The build uses the assemblies of your own game, so start the game with MelonLoader and CustomAlbums at least once first.

With Nix:

```sh
nix run .#install   # build and copy to the game's Mods folder
nix run             # build only
nix run .#test      # run the tests
```

Without Nix, with the .NET 8 SDK:

```sh
dotnet build -c Release -p:GameDir="/path/to/Muse Dash"
```

The result is `bin/Release/net6.0/BetterCustomAlbums.dll`. `GameDir` defaults to
`~/.local/share/Steam/steamapps/common/Muse Dash`.

## How it works

CustomAlbums 4.2.0 can already add charts to a running game, but it often fails:

- While a song of the base game is selected, its `GetByUid` throws an exception, and nothing is added.
- It can read a file that is still being copied.

This mod fixes the first with a patch. For the second, it checks the folder once a second and loads a chart only when the
file is complete.

It relies on internals of CustomAlbums 4.2.0. Newer versions fixed the first problem and work differently inside, so with
them this mod leaves hot reload to CustomAlbums and only adds the chart browser. That combination is not tested.

## Known limits

Tested on Linux with Proton only.

## Credits

CustomAlbums is made by Two Fellas. Charts come from the Muse Dash Modding Community at mdmc.moe. This project is not
affiliated with either of them, or with PeroPeroGames.

## License

[MIT](LICENSE)
