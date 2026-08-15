# New Physics Engine (SFS Mod)

**V1.0 beta — Developer: Hakino**

A zero-invasion physics overhaul for [Spaceflight Simulator](https://store.steampowered.com/app/1718870/) via Harmony runtime patches. No original game files are modified; delete the mod folder to fully uninstall.

## Features

| System | Description |
|---|---|
| **N-body gravity** (Principia-style) | Real-time physics: the ship feels Sun + Earth + Moon + all bodies simultaneously — smooth flybys & slingshots. Under time warp: osculating-orbit N-body propagation with live-updating orbit lines. Primary body switches automatically (Earth → Moon → ...). Field-verified: Moon slingshot to Mercury. |
| **FAR-style aerodynamics** | Airfoil polar curve (slender rocket body) + Mach compressibility corrections (transonic wave drag ×3.5, supersonic lift ×0.75). Lift applied at the center of pressure (attitude coupling). Stall beyond 18° AoA. Amplitudes calibrated to the **SFS 1:20 scale** (lift peak = 1.2× vanilla drag). Zero AoA = identical to vanilla. |
| **Heating** | `T = k·√ρ·v³` (Sutton-Graves simplified), calibrated to SFS 1:20 data. Normal parts (1000K) disintegrate within 1–2s of the peak window; heat shields (6000K) hold for seconds. |

## Install

1. Build (see [Building](#building)) or grab the release DLL.
2. Copy the DLL as:
   ```
   <game root>\Mods\New Physics Engine\New Physics Engine.dll
   ```
3. Toggle in the in-game Mods menu.
4. Verify in the game log:
   ```
   [NewPhysicsEngine] Harmony patches applied OK
   [NewPhysicsEngine] N-body orbit mode: ON
   ```

## Building

Requires the .NET SDK (8.0+).

The project references the original game assemblies (signature-exact, never the recompiled ones):

```
original_dlls/Assembly-CSharp.dll
original_dlls/UnityEngine.CoreModule.dll
original_dlls/UnityEngine.Physics2DModule.dll
original_dlls/0Harmony.dll
```

Copy these DLLs from your game folder (`Spaceflight Simulator_Data\Managed\` and `Mods\*`) into an `original_dlls/` folder next to the repo, or adjust the `<HintPath>` entries in `NewPhysicsEngine\SFSRealPhysics.csproj`.

```
dotnet build NewPhysicsEngine\SFSRealPhysics.csproj -c Debug
```

Output: `NewPhysicsEngine\bin\Debug\netstandard2.1\SFSRealPhysics.dll` — deploy it renamed as `New Physics Engine.dll`.

## Patch Targets (verified against the original Assembly-CSharp.dll)

| Patch | Target | Purpose |
|---|---|---|
| `MultiBodyPatch` | `Planet.GetGravity(Double2)` | N-body perturbation in real-time physics |
| `NBodyOrbitPatch` | `Trajectory.GetLocation` / `CheckPathTransition` | N-body orbit propagation under time warp + live orbit lines |
| `LiftStallPatch` | `AeroModule.ApplyForce` | FAR-style lift/stall/Mach corrections |
| `HeatingPatch` | `AeroFormula.GetTemperature` | √ρ·v³ heating model |

`verify-sfs-api/` is a MetadataLoadContext tool that verifies every patch target and dependency signature against the **original** game DLL before deployment:

```
dotnet run --project verify-sfs-api -- <path to Managed folder>
```

## Repository Layout

```
NewPhysicsEngine/   the mod source (netstandard2.1, self-contained)
verify-sfs-api/     patch-target signature verifier (metadata-only, runs no game code)
```

## Known Limits (beta)

- Maneuver planning / encounter prediction still uses vanilla analytical orbits (Principia-early style).
- Low-orbit N-body effects are physically tiny (solar tidal precession <1°/day) — flybys and high orbits show the dramatic effects.
- Lift is physically zero at the 30 km atmosphere top (density → 0).

## License

MIT — see [LICENSE](LICENSE).
