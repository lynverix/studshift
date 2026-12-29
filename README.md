# Studshift

Studshift turns a Counter-Strike: Source map into Roblox assets, mainly surf maps for the StrafesNET surf system.
Only convert maps you have the creator's permission to convert.

Give it a `.bsp` and you get:

- collision made of ordinary Parts and wedges
- textured meshes for the map and its props
- lights, sky, water, particles and, optionally, the baked CS:S lighting
- parts named for StrafesNET (`Surf`, `Spawn#`, `Trigger#`, `MapStart`, `MapFinish`)

It does not copy gameplay. There are no teleport, timer or stage scripts. The scripts it can add only affect how the
map looks: lighting, showing one sky area at a time, and optional terrain water.

## What you need

- Windows
- Counter-Strike: Source installed through Steam, for the stock textures and models
- Roblox Studio

## Download

Get the ZIP from the [releases page](https://github.com/lynverix/studshift/releases), extract it and run
`studshift.exe`. It is an early beta. You do not need .NET or Java.

## Build from source

This is only needed if you do not use the download. It needs the .NET 10 SDK.


```powershell
git clone https://github.com/lynverix/studshift
cd studshift
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-tools.ps1
powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1
```

`fetch-tools.ps1` downloads BSPSource, the map decompiler, and checks its hash. `publish.ps1` builds
`dist\studshift\studshift.exe`. Keep the `bspsrc` folder next to the exe. The built folder runs without .NET or Java
installed.

## Use

Run `studshift.exe`, or drop a `.bsp` onto it. A page opens in your browser. The [tutorial](docs/TUTORIAL.md) goes
from a map file to a place in Studio.

For the command line, run `studshift --help`.

## Limits

- Some Source materials have no Roblox equivalent. Animation, scrolling and reflections are not reproduced.
- Blended terrain is drawn in steps, so it is not as smooth as in CS:S.
- Simplified terrain collision can be up to 0.25 studs from the ground you see.
- The preview in the app is a rough guide. Check the result in Studio.
- The picture check for links and QR codes can miss things. Look at your pictures before uploading them.

The current state of each feature is in [docs/STATUS.md](docs/STATUS.md).

## Development

```powershell
dotnet test
```

Some tests need CS:S and are skipped without the files they use. Design notes are in [docs](docs).
