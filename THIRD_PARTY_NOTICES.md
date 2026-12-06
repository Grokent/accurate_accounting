# Third-party notices

This repository contains only the Accurate Accounting plugin's own source code. It
does not redistribute any game or third-party assemblies.

## BepInEx 5

- Project: https://github.com/BepInEx/BepInEx
- License: LGPL-2.1

BepInEx is used as the plugin loader and is referenced at compile time only
(`Private = false`); it is not included in this repository or in the built
plugin package. Users install BepInEx separately.

## HarmonyX

- Project: https://github.com/BepInEx/HarmonyX
- License: MIT

Harmony ships with BepInEx 5 and is used at runtime to apply the patches. It is
referenced at compile time only and is not redistributed.

## MonoMod / Mono.Cecil

- Projects: https://github.com/MonoMod/MonoMod, https://github.com/jbevain/cecil
- Licenses: MIT

These are transitive dependencies of HarmonyX and are not redistributed.

## Solar Expanse

Solar Expanse and its assemblies, assets, and trademarks are the property of
SpaceOps. The game's `Assembly-CSharp.dll` is used as a compile-time reference
and is not redistributed. This is an unofficial, fan-made mod with no
affiliation with or endorsement from SpaceOps.
