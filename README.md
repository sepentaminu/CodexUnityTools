# Codex Unity Tools

[![Unity](https://img.shields.io/badge/Unity-6%20%7C%206000.0%2B-000000?logo=unity)](https://unity.com/)
[![UPM](https://img.shields.io/badge/UPM-Git%20installable-2ea44f)](#installation)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE.md)

Editor tooling for rebuilding architectural OBJ/FBX references with editable Unity primitives and baking a validated AI Navigation NavMesh. The package also includes manual blockout tools and an optional token-protected local editor bridge.

> The imported model is used only as a reference. Generated maps are made from standard Unity `Cube` and `Cylinder` primitives with colliders, so they remain easy to inspect, edit and navigate.

## Highlights

- Reconstructs architectural meshes as merged floor blocks, wall blocks and cylindrical columns.
- Automatically detects Y-up, Z-up and X-up source coordinates.
- Preserves detected gaps instead of copying the original mesh as a proxy.
- Generates editable geometry beneath a single `Universal_OBJ_Map` root.
- Bakes `NavMeshSurface` from generated physics colliders only.
- Validates the generated surface independently from other NavMeshes in the scene.
- Provides manual wall, floor, atrium, column, stair and door-opening tools.
- Supports one-key reconstruction with `F8`.
- Includes a loopback-only, session-token-protected Unity Editor bridge.

## Requirements

| Requirement | Version |
| --- | --- |
| Unity | 6 / `6000.0` or newer |
| AI Navigation | `2.0.14` |
| Supported context | Unity Editor |

AI Navigation is declared as a UPM dependency and is installed automatically with this package.

## Installation

### Install a tagged release

1. In Unity, open **Window > Package Management > Package Manager**.
2. Select **+ > Install package from git URL...**.
3. Paste:

```text
https://github.com/sepentaminu/CodexUnityTools.git#v0.1.0
```

You can also add it directly to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.codex.unity-tools": "https://github.com/sepentaminu/CodexUnityTools.git#v0.1.0"
  }
}
```

To follow the latest development version, omit the tag. Tagged releases are recommended for production projects.

> If an older copy exists under `Assets/CodexUnityTools`, remove it before installing the UPM package. Keeping both copies causes a duplicate `CodexUnityTools.Editor` assembly error.

## Universal OBJ Map Builder

1. Import an architectural `.obj` or `.fbx` file and instantiate it in the scene.
2. Select the instantiated model root in the Hierarchy.
3. Open **Tools > Codex > Universal OBJ Map Builder**.
4. Choose **Use selected object**.
5. Leave **Model up axis** on **Auto**, or override it when necessary.
6. Click **AUTO REBUILD WITH PRIMITIVES**.

The builder creates:

```text
Universal_OBJ_Map
└── Auto Primitives
    ├── Floors
    ├── Walls
    └── Columns
```

The reference renderers can be hidden automatically after reconstruction. A `NavMeshSurface` is added to `Universal_OBJ_Map` and configured to collect physics colliders from its children.

### Quick rebuild

Select an instantiated reference model and press `F8`, or choose **Tools > Codex > Quick Rebuild Universal Map**. The package reconstructs the map, rebuilds the NavMesh and saves the open scene.

### Manual corrections

The Scene view tools can add or repair:

- walls between two clicked points;
- rectangular floor slabs;
- circular atriums with a real empty centre;
- cylindrical columns;
- complete stair runs;
- navigable door openings with a generated header.

After editing, choose **Build / Rebuild NavMesh**.

## Included editor commands

| Menu command | Purpose |
| --- | --- |
| `Tools > Codex > Universal OBJ Map Builder` | Automatic reconstruction and manual correction tools |
| `Tools > Codex > Quick Rebuild Universal Map` | Full reconstruction, NavMesh bake and scene save (`F8`) |
| `Tools > Codex > Fix and Rebuild Universal NavMesh` | Normalize the generated root and rebake navigation |
| `Tools > Codex > Legacy > Model Mesh Proxy Builder` | Legacy per-mesh primitive proxy workflow |
| `Tools > Codex > Build Second Floor Blockout` | Project-specific second-floor blockout example |
| `Tools > Codex > Bridge` | Configure the optional local editor bridge |

## Local editor bridge

The bridge listens only on `127.0.0.1` and requires a random token stored in Unity `SessionState`. It does not expose the editor to the local network.

1. Open **Tools > Codex > Bridge**.
2. Copy the displayed session token.
3. Click **Start**.
4. Send a `POST` request to `http://127.0.0.1:47831/`.

```json
{
  "token": "YOUR_SESSION_TOKEN",
  "command": "status"
}
```

Supported commands are `status`, `create_game_object` and `save_scene`. Treat the token like a local password and do not forward the port through a proxy or tunnel.

## Reconstruction notes

- Results depend on the architectural information present in the source triangles.
- Curved or highly decorative surfaces are intentionally approximated with simple primitives.
- Floor detail is controlled by **Floor detail size**; smaller cells increase precision and object count.
- Wall grouping is controlled by **Wall merge gap** and **Minimum wall length**.
- Door gaps are preserved when the source geometry contains a real opening. Use the manual Door tool when it does not.
- NavMesh output still follows the selected Unity Agent Type settings, including radius, height, slope and step height.

## Troubleshooting

### NavMesh produces zero vertices

- Confirm that generated floor cubes exist under `Universal_OBJ_Map/Auto Primitives/Floors`.
- Check the detected up axis and override it if the imported model uses unusual coordinates.
- Verify the selected Agent Type is small enough for the available corridors.
- Use **Tools > Codex > Fix and Rebuild Universal NavMesh**.

### Duplicate editor assembly

Remove either the copy under `Assets/CodexUnityTools` or the UPM package. Only one `CodexUnityTools.Editor.asmdef` should be present.

### Source model is rebuilt instead of primitives

Use **Universal OBJ Map Builder**, not the legacy proxy builder. Generated objects should use Unity primitive meshes and appear beneath `Auto Primitives`.

## توسعه سریع فارسی

مدل OBJ یا FBX را داخل Scene قرار بده، روت مدل را انتخاب کن و از مسیر **Tools > Codex > Universal OBJ Map Builder** روی **Use selected object** و سپس **AUTO REBUILD WITH PRIMITIVES** بزن. ابزار محور مدل را خودکار تشخیص می‌دهد، کف و دیوارها را با آبجکت‌های ساده Unity می‌سازد و NavMesh را Bake می‌کند. برای اجرای سریع همین فرایند می‌توانی `F8` را بزنی.

## License

Released under the [MIT License](LICENSE.md).
