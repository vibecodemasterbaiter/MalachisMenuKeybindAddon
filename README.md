# Malachis Keybinds

A BepInEx addon for Gorilla Tag that adds a **Keybinds** tab to Malachis Menu Reborn, so you can put any mod on a controller button.

It doesn't change Malachis Menu itself: it's a separate plugin that adds the tab while the game runs.

## Features

- Bind any mod or setting to one of 10 inputs: A, B, X, Y, left/right grip, left/right trigger and left/right stick click.
- One mod per button. Each press of the button turns the mod on or off.
- Every button in the tab shows what's on it, e.g. `A Button: Fly`.
- A notification such as `[KEYBINDS] Fly ON` appears for 3 seconds whenever a keybind turns a mod on or off.
- Binds save automatically and load when the game starts.

## Install

1. Install [BepInEx](https://github.com/BepInEx/BepInEx) and Malachis Menu Reborn.
2. Download `MalachisKeybinds.dll` from the [Releases](../../releases) page.
3. Put it in `Gorilla Tag\BepInEx\plugins\MalachisKeybinds\`.

## Use

1. Open Malachis Menu and press **Keybinds**, at the bottom of the main page.
2. Press the button you want to use, for example **A Button: none**.
3. Go to any mod and press it. Instead of turning on, it gets bound to that button.
   - Pressing a different mod later replaces it.
   - Pressing the same mod again unbinds it.
4. Now pressing **A** turns that mod on and off.

**Clear All Keybinds** removes every bind.

Binds are saved in `Gorilla Tag\Malachis_Menu_Reborn\Keybinds.txt`, one line per button (`A;;Fly`).

## Known limitations

- Binds are stored by the mod's name. A bind on a Malachis button that changes its own text (such as the "Change ..." buttons) won't load back after a restart.
- Binding mods to X or Y also triggers anything else that uses those buttons, such as the X + Y panic switch from MalachisPanic.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) and a Gorilla Tag install with BepInEx and Malachis Menu Reborn. The project references the game's own DLLs, which aren't included in this repository.

```
dotnet build -c Release
```

The project expects the Steam install path and Malachis Menu at `BepInEx\plugins\Malachis_Menu_Reborn (1).dll`. If your game is somewhere else:

```
dotnet build -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\Gorilla Tag"
```

A successful build copies `MalachisKeybinds.dll` into `BepInEx\plugins\MalachisKeybinds\`.

## Credits

The keybind system is modeled on the one in ii's Stupid Menu by iiDk.
