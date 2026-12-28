# ManualShotguns

A client mod for **SPT 5.0.1** that puts you in charge of pump-action, tube-fed and break-action shotguns, inspired by the gun handling in *Road to Vostok*.

![Loading a double-barrel and a pump shotgun by hand](media/showcase.gif)

## What it does

- **Work the pump yourself.** After a shot the pump stays as it is until you press the reload key.
- **Load one shell per click.** Reload starts, each click puts in one shell, and reload stops.
- **Double-barrels and the MTs-255.** Reload opens the gun, click loads each shell, and reload closes it. You can close it with only one shell in.
- **Modded shotguns.** Guns are recognised by their animations, so most shotguns added by other mods should work. Fully custom animations may not.

Shotguns with detachable magazines still reload normally.

## Controls

| Key | Action |
|---|---|
| Reload | After a shot: work the pump. Otherwise: start or stop loading |
| Fire | While loading: put in one shell |

It uses your own key binds.

## Install

1. Download the zip from [Releases](https://github.com/Vipeexx2/ManualShotguns/releases/latest).
2. Close the game and the server, then extract the zip into your SPT folder, the one with `EscapeFromTarkov.exe` in it. You should end up with `BepInEx/plugins/ManualShotgun/ManualShotgun.dll`.

## Settings (F12)

![The settings in the F12 menu](media/settings.png)

| Setting | Default |
|---|---|
| Manual Shell Loading | On |
| Manual Pump After Shot | On |
| First Shell Needs Click | On |
| Close Double-Barrel When Full | Off |
| Smooth Double-Barrel | On |
| Better M3 First Shell In Pump Mode | On |
| Smooth KS-23 | On |
| Better M870 Stop When Empty | On |

## Build

Needs the .NET 10 SDK and an SPT install that has been started at least once.

```
dotnet build -c Release -p:SptDir="C:\SPT"
```

See also: [ManualBolties](https://github.com/Vipeexx2/ManualBolties)

## License

[MIT](LICENSE)
