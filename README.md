# Beneath the Veil

*Not everything speaks the truth.*

## Game Overview

**Beneath the Veil** is a single-player, first-person 3D puzzle game for Windows, developed in Unity. It combines logical deduction, exploration, route planning, and resource management.

The player explores a 21-floor tower to locate six gemstones, restore their corresponding sanctuaries, and awaken the Tower's Heart. Each ordinary floor has a hidden identity that determines whether its inscriptions are truthful and whether its elixir heals or poisons the player. Progress depends on evaluating evidence, making informed choices, and managing limited health while navigating a network of elevator connections.

The author of this game intended to create a puzzle experience in which careful reasoning is more valuable than guessing. The game has no combat, platforming challenges, or time limit; its difficulty comes from uncertainty, restricted travel, and the consequences of resource decisions.

## Core Gameplay Mechanics

| Mechanic | Description |
| --- | --- |
| Directed elevator maze | Floors 1–20 each offer three predetermined destinations. Connections are not necessarily reversible, and each ride costs 20 HP. |
| Light and Night | Light floors contain two true inscriptions and a healing elixir. Night floors contain two false inscriptions and a poisonous elixir. Their identities must be discovered or deduced. |
| Elixirs | Each ordinary floor has one single-use elixir. Drinking restores 40 HP or deducts 30 HP, depending on the floor's identity. Alternatively, throwing it at an adjacent Wisdom Veil reveals evidence about a hidden sanctuary. |
| Gemstones and sanctuaries | Six gemstones are located in chests throughout the tower. Each restores a sanctuary on the same floor, providing reusable full healing and a checkpoint. |
| Three lives | The player begins with 100 HP and three lives. Death and manual checkpoint restarts consume lives. Checkpoint recovery preserves discoveries while restoring the saved physical state. |
| Journal and Route Planner | The Journal records observations, inscriptions, discoveries, and logical deductions. The interactive Route Planner visualizes discovered connections and estimates travel costs. |
| Final chamber | Restoring all six sanctuaries enables the player to awaken the Tower's Heart on Floor 21. |

## Design Origins and Inspiration

Beneath the Veil is a reimagining of **Dungeon of Doom**, a Java game the author developed in Grade 10 as a Computer Science final project. The original project was intended to apply the Java programming skills learned in class through an interactive game.

### From MAZE to Dungeon of Doom

The initial inspiration was Christopher Manson's *MAZE: Solve the World's Most Challenging Puzzle* (1985), an illustrated puzzle book originally published with a competition. Its 45 numbered pages represent interconnected rooms. Readers navigate by following numbered doorways to other pages, interpreting illustrations and the accompanying narrative for clues. The challenge is to travel from Room 1 to Room 45 and back in 16 steps, while identifying a hidden riddle and its answer.

The author adapted this idea into a vertical maze rather than a network of rooms and doors. A haunted hotel was initially envisioned, but a simpler dungeon setting was chosen to accommodate the available development time. The resulting Java Swing game, Dungeon of Doom, featured 21 floors connected by an elevator with three possible destinations per ordinary floor. Players followed directional clues, half of which were deliberately false, and collected six gemstones from treasure chests. Healing and poisonous potions helped distinguish reliable clues from misleading ones. Health drained over time outside the elevator, more quickly on deeper floors; the elevator recovered HP but deteriorated if the player stayed inside too long. A writable notes panel supported clue tracking. The player ultimately had to complete a task on Floor 21, return to Floor 1, and solve a final passcode puzzle.

### From Dungeon of Doom to Beneath the Veil

Beneath the Veil retains the vertical maze, restricted elevator destinations, gemstone collection, and connection between potion effects and the reliability of clues. Rather than directly porting the Java game, the author redesigned its systems for an immersive 3D experience in Unity.

| Dungeon of Doom (Java) | Beneath the Veil (Unity) |
| --- | --- |
| 2D image-based, button-driven interface | First-person 3D exploration with physical interactions |
| One directional hint per ordinary floor | Two factual inscriptions per ordinary floor covering identities, routes, gemstone presence, and locations |
| Continuous health drain and deteriorating elevator | Fixed elevator travel cost; no time pressure |
| Potions used for healing, poisoning, and identifying reliable signs | Elixirs also reveal evidence by breaking adjacent Wisdom Veils |
| Manually written notes | Automated evidence tracking, logical deductions, and interactive route planning |
| Gemstones collected for a final chest and return journey | Gemstones restore reusable healing sanctuaries and checkpoints; the final objective is the Tower's Heart |

The redesign shifts the challenge from managing time and following an intended route toward evaluating evidence and planning journeys. It preserves the original game's central idea of navigating a maze through imperfect information while expanding the ways players can discover and use that information.

**Inspiration reference:** Manson, C. (1985). *MAZE: Solve the World's Most Challenging Puzzle*. Henry Holt and Company. [Book record](https://search.worldcat.org/title/Maze-%3A-solve-the-world%27s-most-challenging-puzzle/oclc/37435180) · [Original directions](https://www.intotheabyss.net/christopher-mansons-maze-solve-worlds-challenging-puzzle-directions/).

## Player Experience

The game includes a 34-page guided tutorial, contextual lessons, an in-game How to Play guide, a main menu, pause menu, configurable audio, controls, accessibility, display and graphics settings, exit confirmation dialogs, save and continue functionality, and opening and ending sequences.

For step-by-step gameplay instructions and controls, see the [Player Manual](Documentation/User_Manual.pdf).

## Running the Game

If a packaged Windows build is available, obtain it from the repository’s Releases page. Extract the complete Windows release folder and launch `BeneathTheVeil.exe`. Keep the executable, data directory, runtime folders, and DLLs together. Select New Game or Continue from the main menu.

## Opening and Building the Project

- **Engine:** Unity 6000.3.9f1
- **Platform:** Windows PC
- **Main scene:** `Assets/Game/Scenes/BeneathTheVeil_Tower.unity`

Install the specified Unity version with Windows Build Support. Clone or download the repository, open its root in Unity Hub, and allow Unity to import assets and restore packages. Open the main scene to play in the editor. To create a Windows release with the editor closed, run `Tools/verify.ps1 -Action Release` in PowerShell. The build output is located in `Builds/WindowsRelease/`.

The implementation uses the Universal Render Pipeline, Shader Graph, Input System, uGUI, TextMeshPro, Timeline, Audio Mixer, and Unity Test Framework, alongside Unity's animation, particle, physics, and asset systems. Generated build outputs and Unity caches are excluded from the source repository.

## Documentation

- [Player Manual](Documentation/User_Manual.pdf) — narrative guide, practical gameplay reference, and complete controls.
- [Technical Design](Documentation/Technical_Design.pdf) — gameplay systems, architecture, Unity techniques, testing, and script reference.
- [Credits and Licenses](CREDITS.md) — third-party resources and attribution.
