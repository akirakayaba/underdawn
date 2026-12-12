Underdawn is a top-down roguelike action video game made for PC players who want fast-paced gameplay with changing combat styles. Unlike other roguelike games that have strict character builds, Underdawn challenges players to fight through different objectives in waves, and steal defeated enemies' elemental abilities to alter their effectiveness against ever-changing threats. The player will have to constantly adapt on the go, making quick decisions to survive.

## Screenshots

| Title Screen | Combat |
| :---: | :---: |
| ![Title Screen](other/screenshots/screenshot1.png) | ![Combat](other/screenshots/screenshot2.png) |
| **Elemental Burst Attack** | **Boss Encounter** |
| ![Elemental Burst](other/screenshots/screenshot3.png) | ![Boss Fight](other/screenshots/screenshot4.png) |

## Team Members and Main Responsibilities
* **Gavin Mills** – Lead game designer and scrum master (sprint tracking, milestone management, gameplay/wave balance, and project documentation)
* **Rahul Krishna Vihar Anilkumar** – Core game logic and physics systems
* **Luke Liu** – UI/HUD design, layout and asset management
* **Raghav Dhawan** – Player data architecture, save persistence & elemental matchup data structures

## Core Mechanics and Features
* **Enemy elemental ability stealing:** Defeat enemies in the game, and absorb their elemental abilities (for example: fire, water, grass) on the fly to switch your combat effectiveness.
* **Single-element constraint:** You are only able to hold one elemental ability at a time. When absorbing a new ability, you replace your previous held one.
* **Elemental matchups:** Each elemental ability has strengths and weaknesses with damage when against other element types.
* **Elemental Burst attack:** You have the ability to release your current element with an area blast attack, useful as a panic button when swarmed by enemies.
* **Status effects:** Each elemental ability gives the attacked person a status effect (for example, lit on fire, frozen from ice, etc).
* **Gained-ability sprint:** When absorbing an elemental ability, you gain a speed increase for a short period of time.
* **Wave-based arena progression:** You play through randomized waves with different objectives that also contain environmental hazards, mini-bosses, and boss encounters.

<img src="other/screenshots/screenshot5.png" alt="Element Chart" width="700" />

## Tech Stack and Versions
* **Game Engine:** Godot Engine `4.7.2-stable` (.NET / Mono)
* **Primary Language and SDK:** C# (`Godot.NET.Sdk/4.7.2`) targeting **.NET 8.0** (`net8.0` for Desktop; `net9.0` configured for Android targets)
* **Audio Tooling:** Python 3 (`tools/make_music.py`, `tools/make_undead_music.py`, `tools/make_sfx.py`)
* **Target Platform:** Windows PCs

## Getting Started (Local Setup)

### Prerequisites
1. Install **Godot Engine 4.7.2 (.NET / Mono version)** and the **4.7.2 Mono export templates**.
2. Install the **.NET 8.0 SDK** (`net8.0`).
3. Install **Python 3** if you want to regenerate placeholder audio files.

### Clone the Repository and Run the Project
* git clone https://github.com/akirakayaba/underdawn.git
* cd (your project folder)

### Environment and Configuration
* **Underdawn** is an offline and single-player game that uses no external APIs or cloud services. No .env file or secret keys are required.
* Save data, user settings, and keybindings are stored under (%APPDATA%\Godot\app_userdata\UnderDawn\ on Windows PCs).

## Controls
### The player can change their controls in the settings, however the default controls are:
* Keyboard: Move WASD, attack J / K (hold for a charged hit, J J K = spin), skill L, element burst I, absorb element / enter portal F, jump Space, dash Shift, map M, pause Esc.

* Gamepad: Move left stick / d-pad, attack X / Y, jump A, dash B, skill RB, burst LB,
absorb element / enter portal RT, map Back, pause Start.

## How a run goes
### Starting a new game will ask for your wanted difficulty: 
* **Easy:** Enemies have 70% health, and you take 50% less damage.
* **Normal:** Enemies have 100% health, and you take the normal amount of damage.
* **Hard:** Enemies have 150% health, 15% faster, and you take 50% more damage.

* It stays the same when you die and retry, and is saved with the run.

1. **The Grassland** (map 1, `grassland.tscn`): 4 waves. Wave 1 is a plain fight, wave 2 has a
   random objective (defeat / survive / hunt the elites) and hazards, wave 3 is a mini boss,
   wave 4 the boss. Step onto the portal's steps and press **F** to go to map 2
   (health and element come with you, the run is saved when you arrive).
2. **The Undead Crypt** (map 2, `undead.tscn`): 5 waves with a mini boss on wave 3 and the
   final boss on wave 5. Beating it shows the win screen.

* Dying in the game sends you back to wave 1 in the Grassland.

* Waves, bosses and hazards are set on each map's `Objects/WaveManager` node in the inspector.

* The portal can be made to stay sealed until all waves are cleared using (`LockedUntilWavesCleared`).

## Exporting
`export_presets.cfg` has Windows Desktop and Linux presets: Project > Export > Export Project
(needs the 4.7.2 mono export templates and an internet connection for the .NET publish step).

## Tests
* Automated tests for the game mechanics are in `tests/`. Run them from the project folder:

* Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . res://tests/test_runner.tscn

* Every check prints PASS / FAIL and the exit code is the number of failed checks. The tests use their own save file, so they never touch your save. (42 tests, covering combat, elements, waves, bosses, hazards, the portal and both maps.)

* `tests/screenshot.tscn` is a small dev tool that opens a level, sets up a situation and saves a
screenshot (see the comment at the top of `tests/ScreenshotTool.cs`).

## Placeholder audio
* Music and sound effects are generated by `tools/make_music.py`, `tools/make_undead_music.py` and `tools/make_sfx.py`. Replace any file in `assets/audio/` with a real audio file of the same name.

## Logs
* Errors and crashes are written to `user://logs/error_log.txt` (on Windows: `%APPDATA%\Godot\app_userdata\UnderDawn\logs\error_log.txt`).

* Every engine error, warning and C# exception goes there with the file and line. When the game crashes a crash report `crash_<date>_<time>.txt` is saved next to it (what the game was doing + the end of the log, newest 5 kept). If the game was killed without an exception (engine crash, freeze, forced close), the next time you start the game notices it, and writes the report and will show its path on the title screen.
