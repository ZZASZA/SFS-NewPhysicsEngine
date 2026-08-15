# New Physics Engine v1.0 (Developer: Hakino)

**Beta build for internal testing.**

A zero-invasion physics overhaul for Spaceflight Simulator via Harmony runtime patches.
No original files are modified — delete the mod folder to fully uninstall.

## Features

| System | What it does |
|---|---|
| **N-body gravity** (Principia-style) | Real-time physics: ship feels Sun + Earth + Moon + all bodies simultaneously (smooth flybys and slingshots). Under time warp: osculating-orbit N-body propagation — orbit lines update live. Primary body switches automatically (e.g. Earth → Moon). |
| **FAR-style aerodynamics** | Airfoil polar curve (slender rocket body) + Mach compressibility corrections (transonic wave drag ×3.5, supersonic lift ×0.75). Lift applied at the center of pressure (attitude coupling). Stall beyond 18° AoA. Amplitudes calibrated to the 1:20 scale (lift peak = 1.2× vanilla drag). Zero AoA = identical to vanilla. |
| **Heating model** | `T = k·√ρ·v³` (Sutton-Graves simplified), calibrated to SFS 1:20 data. Hot reentry: normal parts (1000K) disintegrate in 1–2s of peak, heat shields (6000K) hold for seconds. |

## Install

Copy `New Physics Engine.dll` into:
```
<game root>\Mods\New Physics Engine\New Physics Engine.dll
```
Toggle in the in-game Mods menu. Verify in the log:
```
[NewPhysicsEngine] Harmony patches applied OK
[NewPhysicsEngine] N-body orbit mode: ON
```

## Testing Guide

| Test | How |
|---|---|
| N-body slingshot | Orbit the Moon with a low relative velocity — trajectory bends smoothly; use it to slingshot toward inner planets (Moon → Mercury is possible) |
| Live orbit lines | Open the map under time warp — the orbit line is the osculating orbit of your current state and updates live |
| Aerodynamics | Inside the atmosphere (<30km, real-time physics, >800 m/s), turn hard to create angle of attack — lift pushes the rocket sideways; >18° stalls (drag spikes) |
| Heating | Reenter from orbit (retro-burn) in real-time physics — parts overheat and disintegrate at the peak-heat window (5–10km) |

## Known Limits (beta)

- Maneuver planning / encounter prediction still uses vanilla analytical orbits (Principia-early style)
- Low-orbit N-body effects are physically tiny (solar tidal precession <1°/day) — flybys and high orbits show the dramatic effects
- Lift is physically zero at the 30km atmosphere top (density → 0)

## Build

```
dotnet build SFSRealPhysics.csproj -c Debug
```
Output: `bin\Debug\netstandard2.1\SFSRealPhysics.dll` (deploy renamed to `New Physics Engine.dll`).
Patch targets are verified against the original Assembly-CSharp.dll by `mods-dev\verify-sfs-api`.
