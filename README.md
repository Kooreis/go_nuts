# Go Nuts

Winter reaches the park in three minutes. Guide the squirrel through the grounds, climb for a better view, and bring twelve nuts back in your inventory before the blizzard arrives.

## Play on Windows

Download **GoNuts-Windows-x64.zip**, extract the entire archive into a writable folder, and double-click **GoNuts.exe**. The build includes the Windows park, squirrel and movement runtime. It opens a solo round directly in the park. [Download the Windows release](https://github.com/Kooreis/go_nuts/releases/latest)

Press **Space** when the beach prompts you to jump. The countdown begins after the squirrel lands and you have control. Move with the park’s regular squirrel controls and walk over an acorn cache to collect it. The mode plants caches around your starting position on supported surfaces. Fresh acorns, walnuts and almonds carried in your inventory count toward the quota. Nuts in chests and nuts you held when the round began do not count. Dropping or eating nuts lowers your total until you win.

The HUD shows the countdown and your current haul. Snow and wind build as winter approaches. **F7** starts another round after a win or loss. A replay plants a new set of caches around the squirrel. Close the game window to exit. Go Nuts keeps its profile in `%LOCALAPPDATA%\Go Nuts\Winter Run`.

To change the quota or round length, launch the game from PowerShell with your preferred settings.

```powershell
.\GoNuts.exe --seconds 240 --quota 18
```

## Build from source

The new code comprises the Lua game mode in `mod/Scripts`, the Windows launcher in `launcher`, and the transparent weather HUD in `ui`. The squirrel, level, physics, animations, inventory and pickup actors run in the shipped Unreal Engine 5.4.4 game. The Windows build targets Squirreled Away Steam build **19413991**.

Use Windows x64, .NET Framework 4.8, the matching installed game and the official **UE4SS_v4.0.0.zip**. From the root of this repository, run the packaging script with an empty output directory outside the source tree. It builds the launcher and HUD, copies the required runtime files, and verifies every entry in the resulting ZIP. [UE4SS release](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0)

```powershell
.\packaging\Build-Windows.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Squirreled Away' `
  -UE4SSZip "$env:USERPROFILE\Downloads\UE4SS_v4.0.0.zip" `
  -OutputDirectory "$env:USERPROFILE\Downloads\GoNuts-build"
```

The release includes original third-party runtime and content notices. [Included software and credits](THIRD-PARTY-NOTICES.md)
