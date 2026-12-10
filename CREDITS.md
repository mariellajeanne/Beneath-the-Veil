# Author
**GitHub:** [mariellajeanne](https://github.com/mariellajeanne)

# Asset and package credits

## Original project content

The tower and environment models, procedural textures, URP materials, Shader Graphs, animations, Timeline, particles and synthesized atmospheric audio in `Assets/Game` were created for this project using the included authoring scripts. The gameplay, journal and interface build on that original project content.

Authoring utilities are in `Tools/` and `Assets/Game/Scripts/Editor/Builder`. Original interface graphics include the HUD and Journal icons, edge-glow texture, ending gradients and glow sprites. The Floor 21 medallion is a procedural mesh. Atmospheric audio and the remaining synthesized effects are produced by the included audio tools.

## Audio assets

| Asset | Creator | Use |
| --- | --- | --- |
| Footsteps – Essentials | Nox_Sound | Recorded tile walking and running sounds |
| Rock Cracking | Gaming Sound SFX | Stone Heart fracture sequence |
| Rock Breaking | BGJS Sound Effects | Stone Heart shattering sequence |

## Fonts

| Font | Use | Source and license |
| --- | --- | --- |
| Cinzel | Titles and prominent architectural/HUD floor numbers | [Google Fonts / Cinzel](https://github.com/google/fonts/tree/main/ofl/cinzel), copyright The Cinzel Project Authors. SIL Open Font License 1.1. Source font and license preserved in `Assets/Game/UI/Fonts/Cinzel.ttf` and `Cinzel-OFL.txt`. The bundled `Cinzel-Black.ttf` is a static weight-900 instance of the same font; see `Cinzel-Black-README.txt` for the derivation. |
| Libre Baskerville (regular and italic) | Narrative passages: opening, travel message and the three ending screens | [Google Fonts / Libre Baskerville](https://github.com/google/fonts/tree/main/ofl/librebaskerville), copyright 2012 The Libre Baskerville Project Authors. SIL Open Font License 1.1. Source fonts and license preserved in `Assets/Game/UI/Fonts/LibreBaskerville-Regular.ttf`, `LibreBaskerville-Italic.ttf` and `LibreBaskerville-OFL.txt`. |
| Source Sans 3 | Functional interface text | [Adobe Source Sans](https://github.com/adobe-fonts/source-sans), copyright Adobe. SIL Open Font License 1.1. Source font and license preserved in `Assets/Game/UI/Fonts/SourceSans3-Regular.ttf` and `SourceSans3-OFL.txt`. |
| Liberation Sans | Existing TMP content and glyph fallback | Supplied with Unity TMP Essential Resources; its existing font/license resources are retained under `Assets/TextMesh Pro`. |

Cinzel, Libre Baskerville and Source Sans 3 are UI font assets, not additional Unity packages. Generated TMP SDF font assets remain editable and reference their bundled source fonts.

## Unity packages

Unity Registry and built-in packages supply the Universal Render Pipeline (including Shader Graph), Input System, Timeline, uGUI/TextMeshPro, Test Framework and required engine/editor modules. See `Packages/manifest.json` and `Packages/packages-lock.json` for the installed versions and package-specific licenses.

Unity and its package contributors are acknowledged for the engine and development tools. Font authors and their licenses are credited above; their license files remain included in the project and Windows distribution.
