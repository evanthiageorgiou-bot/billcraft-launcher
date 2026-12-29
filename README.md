# BillCraft Launcher

A simple Windows launcher for playing Minecraft: Java Edition 26.4 through [Horizon](https://github.com/horizon-rust/horizon). Pick Turbo, Smooth or Pretty and press Play.

![BillCraft Launcher](docs/img/smooth.png)

You need your own copy of Minecraft: Java Edition. The first time you press Play, BillCraft downloads Horizon's official command-line program, checks it against its published SHA-256, and uses it to sign you in and install the game.

## Versions and mods

My versions makes a version from any Minecraft release, with Fabric, Quilt, Forge or NeoForge and optional speed mods. Mods searches Modrinth. CurseForge mods are downloaded in the browser and dropped into the window.

## Build and install

It builds with the C# compiler that comes with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File install.ps1
```

`install.ps1` copies the app to your user folder and adds it to the Start menu.

## Folders

- `src`: the launcher
- `docs`: the website, served by GitHub Pages. `docs/download` holds the built app, so copy a new build there after changing `src`.

Not an official Minecraft product. Not approved by or associated with Mojang or Microsoft. Not made by the Horizon team.
