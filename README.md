# Go Nuts

Bring your haul back to the entrance before winter claims the branch. Up to eight squirrels share a round across four maps. Walk over marked caches in the soil and bark, keep an eye on your stamina, and help KO'd friends back to their feet.

## Play on Windows

If this folder contains **GoNuts.exe** and a **runtime** folder, open **GoNuts.exe** to play directly. Use **Host a branch** for a solo demo or share its private invite link for multiplayer.

For an update ZIP, extract a fresh copy of the [Go Nuts v1 Windows release](https://github.com/Kooreis/go_nuts/releases/tag/v1.0.0), then extract the update into that folder alongside its existing **GoNuts.exe**, replacing the files when prompted. Open **GoNuts.exe**. The first round defaults to borderless fullscreen and uses a pixelated render with color-graded lighting. Profiles live under %LOCALAPPDATA%\Go Nuts\Branch.

1. **Host a branch**, then copy the private invite link. Friends paste it into **Join a branch**. The title and lobby render in Unreal, with engraved wood lettering and animated game squirrels. A room works with one to eight players. For internet play, the host must be reachable on TCP 47821, for example through a forwarded port or a shared private network. A host can set the advertised address with --advertise and the listening port with --port.
2. When everyone is ready, the host opens map selection and picks the fallback map. Everyone can vote. The lottery draws one squirrel who voted and uses their choice. The timer starts after the players finish loading.
3. Walk over a nut to pick it up in your mouth. A regular acorn is worth one and a glowing golden acorn high in the canopy is worth ten. Press **E** or controller **X** at the entrance to stash your mouthful. When you are ready to finish, press **G** or controller **Y** at the entrance. Only the value brought back by returning squirrels counts toward the team quota.
4. Sprint with **Shift** or **L3**. Sprinting and swimming drain stamina. A squirrel that runs out while swimming washes ashore and can be revived by a teammate using **E** or **X** nearby. If nobody can revive the team, the remaining nuts are lost.
5. Once frozen or returned, use the arrows or controller bumpers to switch between surviving squirrels. Move the spectator camera with **WASD** and the mouse, or with the sticks.
6. Turn on **Mic** in the lobby to use proximity voice during the round. Enable **Push to talk** to transmit only while holding **V**. Voice fades with distance and uses the Windows default input and output devices.

## Squirrel skills

Select your squirrel on the title screen or the branch to open its skill tree. Return five points of nut value to earn one level and one skill point, up to level 100. Each perk rank costs four points. Spend or refund ranks between rounds. Cheek Pouch increases capacity from one nut to five. Its final rank extends pickup reach. The other perks reduce sprint and swim drain, speed up recovery, or help you hold out in the cold. Skill progress is saved locally across rounds and editions.

To change the room length and quota, launch from PowerShell.

    .\GoNuts.exe --seconds 240 --quota 18

## Steam and Epic

The **steam** and **epic** branches select the corresponding account provider. Both editions can join the same room via a private link. Account sign-in and native friend invitations require their respective Go Nuts registrations.

- Steam uses the running Steam client. For developer builds, use the assigned Go Nuts AppID in GO_NUTS_STEAM_APP_ID.
- Epic uses Epic Account Services and EOS Connect. Provide the Windows x64 EOS native library and C# bindings at build time. The account companion reads GO_NUTS_EPIC_PRODUCT_ID, GO_NUTS_EPIC_SANDBOX_ID, GO_NUTS_EPIC_DEPLOYMENT_ID, GO_NUTS_EPIC_CLIENT_ID and GO_NUTS_EPIC_CLIENT_SECRET from its environment. The Epic launcher can pass an exchange code at startup. Keep environment files and account credentials out of the repository. Provision friends access and Custom Invites for the deployment.

## Build from source

Use Windows x64, .NET Framework 4.8, Squirreled Away Steam build **19413991**, and the official **UE4SS_v4.0.0.zip**. Use an output directory outside the source checkout. The launcher, room service, branch menu, weather HUD and Lua game-mode scripts ship together. The full local build stages the compatible Unreal runtime from the installation and verifies every archived file. [UE4SS v4.0.0](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0)

    .\packaging\Build-Windows.ps1 -GameDirectory 'C:\Path\To\Squirreled Away' -UE4SSZip 'C:\Path\To\UE4SS_v4.0.0.zip' -OutputDirectory 'C:\Path\To\GoNuts-build'

Choose the branch for the desired provider or specify -Channel explicitly. For Epic, pass -EosSdkDirectory with Epic.OnlineServices.dll and EOSSDK-Win64-Shipping.dll. Add -UpdateOnly to build a smaller ZIP containing the Go Nuts update for an existing v1 folder.

Add **-StageOnly -Channel direct** to stage a playable demo in an empty directory. The demo uses private rooms and ships without the embedded web browser or startup logo movies.

The local **cooked-assets** directory contains the four maps and their streaming cells, squirrel assets, water Blueprints, and the selected packages' transitive dependencies from the shipped Windows build. **asset-inventory.json** records source paths, hashes, and unresolved references. These are Windows-cooked IoStore payloads. The playable demo uses the compatible mounted containers and the original compiled movement and water code.

[Third-party notices](THIRD-PARTY-NOTICES.md)
