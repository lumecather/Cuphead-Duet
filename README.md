# Cuphead / Duet

An online co-op mod for Cuphead 1.3.4 on Steam for Windows. Each player uses their own PC and keyboard. Join via a Steam invite or a lobby code.
!!! A very buggy mod; it’s still being fixed.

## Installation

1. Download [Cuphead-Duet-Setup-coop.5.exe](https://github.com/lumecather/Cuphead-Duet/releases/download/v1.3.2-coop.5/Cuphead-Duet-Setup-coop.5.exe) and close the game.
2. In Steam, right-click Cuphead and select **Manage → Browse local files**. Copy the path to the folder containing `Cuphead.exe`.
3. Run the installer, paste the path, and click **Install** (`Установить`). Follow the same steps to update. The installer backs up any files it replaces in `CupheadCoop\backup`.

## Playing together

Both players need the same version of the mod. Launch Cuphead through Steam and press **F9**. The host creates a lobby and invites the other player. To join by code, the host clicks **Copy code** (`Копировать код`), and the guest pastes it into the lobby code field and clicks **Join by code** (`Войти по коду`). Direct LAN connection is available in Settings (`Настройки`).

If the guest gets stuck on the title screen, they can select a save slot, enter the world map, and rejoin the lobby from there.

## Release status

`1.3.2-coop.5` is a test build. The mod syncs parry and hit animations and revives, with the host controlling the transition to the results screen. Attacks and projectiles may still desync in some boss fights. The installer and menu startup have been tested. The parry and revive fixes in this build still need testing with two players.

When reporting a bug, include the mod version, the level, which player was hosting, and what each player saw. Attach `CupheadCoop\CupheadCoop.log` from both PCs after reviewing the logs for anything you prefer to keep private.

## Building from source

You'll need a local installation of Cuphead 1.3.4 and the .NET Framework compiler. Run these commands in PowerShell from the repository root:

```powershell
.\build.ps1 -Game "D:\SteamLibrary\steamapps\common\Cuphead"
.\installer\build-installer.ps1
```

The first script builds `CupheadCoop.dll` using the libraries from your local game installation. The second builds the standalone installer.

## Credits and licenses

- Duet is based on [CupHeadCoop by SHAIDERWOW](https://github.com/SHAIDERWOW/CupHeadCoop/tree/40e72e2). The mod code is distributed under the [MIT license](LICENSE).
- [Harmony 1.2.0.1](https://github.com/pardeike/Harmony/tree/v1.2.0.1) is distributed under the [MIT license](LICENSE-Harmony.txt).
- The installer includes the official Unity Doorstop 4.5.0 loader for Windows x64, distributed under [LGPL 2.1](LICENSE-Doorstop.txt). [Download the corresponding source code](https://github.com/NeighTools/UnityDoorstop/archive/refs/tags/v4.5.0.tar.gz).
