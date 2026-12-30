# BillCraft Launcher

A launcher for Minecraft: Java Edition on Windows, Mac and Linux. The built-in version plays through [Horizon](https://github.com/horizon-rust/horizon), and you can add modpacks and versions of your own.

![BillCraft Launcher](docs/img/home.png)

You need your own copy of Minecraft: Java Edition. The first time you press Launch, BillCraft downloads Horizon's official command-line program, checks it against its published SHA-256, and uses it to sign you in and install the game.

## What it does

- Installs whole Modrinth modpacks, and exports a version as a `.mrpack`
- Makes versions from any Minecraft release, with Fabric, Quilt, Forge or NeoForge
- Adds mods, resource packs, shader packs and data packs from Modrinth, or from files such as CurseForge downloads
- Looks after worlds, screenshots and servers
- Copies versions from other launchers

The layout is inspired by [X Minecraft Launcher](https://github.com/Voxelum/x-minecraft-launcher). BillCraft's code is its own.

## Download

Get it from the [website](https://evanthiageorgiou-bot.github.io/billcraft-launcher/) or the [releases](https://github.com/evanthiageorgiou-bot/billcraft-launcher/releases/latest).

## Build

It needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project app
```

`packaging/pack.sh` makes the download for the system it runs on. GitHub builds, tests and opens the app on Windows, Linux and both kinds of Mac after every change, and a tag such as `v2.0.0` publishes a release.

## Folders

- `app/Core`: everything without a window: the engine, Modrinth, mod files, settings
- `app/UI`: the window, made with [Avalonia](https://avaloniaui.net)
- `tests`: a stand-in engine, and checks that click through the real window
- `packaging`: turns a build into a download
- `docs`: the website, served by GitHub Pages
Not an official Minecraft product. Not approved by or associated with Mojang or Microsoft. Not made by the Horizon team.
