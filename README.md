# ManualShotguns

A client mod for **SPT 5.0.1** and **SPT 4.1.7** that puts you in charge of pump-action, tube-fed and break-action shotguns, inspired by the gun handling in *Road to Vostok*.

![Loading a double-barrel and a pump shotgun by hand](media/showcase.gif)

## What it does

- **Work the pump yourself.** After a shot the pump stays as it is until you press the reload key.
- **Load one shell per click.** Reload or *Detach magazine* starts, each click puts in one shell, and the same keys stop.
- **Double-barrels and the MTs-255.** Reload opens the gun, click loads each shell, and reload closes it. You can close it with only one shell in.
- **Modded shotguns.** Guns are recognised by their animations, so most shotguns added by other mods should work. Fully custom animations may not.

Shotguns with detachable magazines still reload normally. For those, get [ManualReloading](https://github.com/Vipeexx2/ManualReloading).

## Controls

| Key | Action |
|---|---|
| Reload | After a shot: work the pump. Otherwise: start or stop loading |
| Detach magazine | The same as reload |
| Fire | While loading: put in one shell |
| Pump Key (optional, set it in F12) | After a shot: work the pump. Can also be held to load |

It uses your own key binds. With [ManualReloading](https://github.com/Vipeexx2/ManualReloading) installed, its Unload, Insert and Rack keys work here too.

## Install

1. Download the zip for your SPT version from [Releases](https://github.com/Vipeexx2/ManualShotguns/releases/latest). The two are not interchangeable.
2. Close the game and the server, then extract the zip into your SPT folder, the one with `EscapeFromTarkov.exe` in it. You should end up with `BepInEx/plugins/ManualShotgun/ManualShotgun.dll`.

## Settings (F12)

![The settings in the F12 menu](media/settings.png)

| Setting | Default |
|---|---|
| Reload Overhaul (off: only work the pump by hand) | On |
| First Shell Needs Click | On |
| Close Double-Barrel When Full | Off |
| Manual Pump After Shot | On |
| Pump Key | Not set |
| Hold Reload Key To Load | Off |
| Hold Left Click To Load | Off |
| Ignore Extra Clicks | On |
| Click Again To Stop | Off |
| Smooth Double-Barrel | On |
| Smooth KS-23 | On |
| Better M3 First Shell In Pump Mode | On |
| Better M870 Stop When Empty | On |

## Build

Needs the .NET 10 SDK and an SPT install that has been started at least once. `Spt` is 5 for SPT 5.0 and 4 for SPT 4.1.7.

```
dotnet build -c Release -p:Spt=5 -p:SptDir="C:\SPT"
dotnet build -c Release -p:Spt=4 -p:SptDir="C:\SPT 4.1.7"
```

See also: [ManualBolties](https://github.com/Vipeexx2/ManualBolties) and [ManualReloading](https://github.com/Vipeexx2/ManualReloading)

## License

[MIT](LICENSE)
