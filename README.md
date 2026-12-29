# BillCraft Launcher

A simple Windows launcher for playing Minecraft: Java Edition 26.4 through [Horizon](https://github.com/horizon-rust/horizon). Pick Turbo, Smooth or Pretty and press Play.

![BillCraft Launcher](docs/img/smooth.png)

You need your own copy of Minecraft: Java Edition.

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
