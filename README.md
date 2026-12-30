# BillCraft Launcher

A Windows launcher for Minecraft: Java Edition. The built-in version plays through [Horizon](https://github.com/horizon-rust/horizon), and you can add modpacks and versions of your own.

![BillCraft Launcher](docs/img/home.png)

You need your own copy of Minecraft: Java Edition. The first time you press Launch, BillCraft downloads Horizon's official command-line program, checks it against its published SHA-256, and uses it to sign you in and install the game.

## What it does

- Installs whole Modrinth modpacks, and exports a version as a `.mrpack`
- Makes versions from any Minecraft release, with Fabric, Quilt, Forge or NeoForge
- Adds mods, resource packs, shader packs and data packs from Modrinth, or from files such as CurseForge downloads
- Looks after worlds, screenshots and servers
- Copies versions from other launchers

The layout is inspired by [X Minecraft Launcher](https://github.com/Voxelum/x-minecraft-launcher). BillCraft's code is its own.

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
