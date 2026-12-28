# BF-Portable 2026 Launcher — Launch Guide

BF-Portable 2026 Launcher is a single window for the local **BF-Portable 2026** collection (Battlefield 3, Battlefield 4, Battlefield Hardline, Bad Company 2 and Battlelog). It starts the stand and the game servers, configures them, confirms the Blaze login, provides an RCON console and a MapList editor, supports bot servers, keeps a settings history and copies client files into the game folder. The profile is pinned to “BF-Portable 2026” — no separate profile selection is needed.

The interface language is switched with the flags in the top-right corner (7 languages; Russian by default). In this guide, button and section names are shown `like this` — they match the labels in the launcher window.

## 1. What you need

- Windows 10/11 x64.
- .NET is not required — the launcher is shipped self-contained (everything you need is in the `BF-Portable-2026-Launcher` folder).
- The **BF-Portable 2026** folder (for example, `C:\BF-Portable2026`) with all of its contents: `Xampp`, `blazeserver`, `Battlefield_4_Server`, `Battlefield_3_Server`, `Battlefield_BFH_Server`, `Battlefield_bc2_Server`, `BFBC2-EMU`, `client files`.
- The launcher build folder — the one containing `BF-Portable-2026-Launcher.exe`. Start exactly that exe: the DLLs and `BF-Portable-2026-Launcher.runtimeconfig.json` live next to it, so the exe alone will not run.

Paths on this computer:

| Item | Location |
|---|---|
| Launcher | `C:\BF-Portable2026\BF-Portable-Launcher\BF-Portable-2026-Launcher.exe` |
| CLI (optional) | `C:\BF-Portable2026\BF-Portable-Launcher\bf-launcher-cli.exe` |
| BF-Portable 2026 collection | `C:\BF-Portable2026` |

## 2. First launch

1. Start `BF-Portable-2026-Launcher.exe`.
2. Open the `Settings` section (the icon in the left rail).
3. Choose the collection folder: click `Browse…` and pick the portal folder, or type the path manually (for example, `C:\BF-Portable2026`).
4. The profile is pinned to “BF-Portable 2026” — no separate profile selection is needed.
5. Click `Save and detect`. The launcher will detect the stand contents and the number of services.
6. Make sure “Automatically fix paths in XAMPP and portal configs on startup” is ticked: the launcher will insert the current paths itself and keep `*.launcher-bak` backups of the changed files. The `Check configs` button shows what would be fixed without changing anything.
7. Adjust “Launcher behavior” if needed:
   - “Auto-restart crashed game servers” — on by default;
   - “Start the selected launch preset when the launcher opens” — optional;
   - “Minimize to tray when closing the window” — optional.


## 3. Quick start: launching servers

1. Open the `Services` section.
2. Tick “Auto-start” next to the game servers you need, for example “Battlefield 4 Server 1” or “Battlefield BC 2 Server 1”. The selection is saved between runs.
3. Click `Start stand` at the top. The launcher brings up MySQL, Apache, BlazeServer and the BC2 emulator one by one — no game servers. Wait for “Stand started (4 of 4)”.
4. Click `Start servers (N)`. Only the ticked servers will start; if the stand is not running yet, the launcher starts it first. The `Start` button on a card starts a single server with its dependencies.
5. Wait for the “running” status and the “Blaze OK” badge on the card — the server has registered with the local Blaze. For BF3 the Blaze login takes up to ~40 s, for BF4 and Hardline — up to ~30–50 s.
6. Open `Servers and portal` and click `Open Battlelog in a window` (or `Open in browser`). Log in to Battlelog, pick a server and click Join.

Shortcut: the `All + portal` button at the top starts the stand and the ticked servers, then opens Battlelog right away.

### Launch presets

Under the header, use the “Preset:” selector and click `Start preset`: the launcher starts the stand, the preset's servers and (if enabled in the preset) opens Battlelog. `Stop` stops the preset's game servers without stopping the stand. `Edit…` opens the preset editor: rename a preset, tick the servers you need (the stand starts automatically), toggle opening Battlelog, create a new preset or delete one. A preset cannot contain both a regular server and a bot server of the same game.

The default presets are “BF4 — bots”, “BF3 — bots”, “Battlelog only” and “BF4 — no bots”. When auto-start on launcher launch is enabled, the selected preset is started.

If no server has “Auto-start” ticked, the launcher asks you to tick one when you click `Start servers`.

## 4. How it works and which ports are used

- **Stand** — MySQL (portal database), Apache (Battlelog web server), BlazeServer (EA Blaze emulator: authentication, stats, server browser) and the BC2 emulator (MASE). The `Start stand` and `Stop stand` buttons control only these.
- **Game servers** — 4 instances each of BF4, BF3, Hardline and BC2. Each has its own card: `Start` / `Stop`, `Configure` and the “Auto-start” checkbox. The “Client (BFUlauncher)” service is started manually only and is not included in “Start servers” or “Stop all”.
- **Top buttons**: `Start stand`, `Stop stand`, `Start servers (N)`, `Stop servers` (game servers only, the stand stays up), `All + portal`, `Stop all` (servers and stand).

| Component | Purpose | Ports |
|---|---|---|
| Battlelog (Apache) | Portal HTTP / HTTPS | TCP 80, 443 |
| MySQL | Portal database | TCP 3306 |
| BlazeServer | EA Blaze emulator | TCP 10080, 10081, 42127 |
| BC2 emulator (MASE) | Plasma / Theater for BC2 | TCP 19021, 19026, 18390, 18395, 9946 |
| BF4, instances 1–4 | Game servers | UDP 25100–25103; RCON TCP 47800–47803 |
| BF3, instances 1–4 | Game servers | UDP 25300–25303; RCON TCP 47900–47903 |
| Hardline, instances 1–4 | Game servers | UDP 25200–25203; RCON TCP 47600–47603 |
| Bad Company 2, instances 1–4 | Game servers | UDP 19567–19570; RCON TCP 47400–47403 |
Bot servers (`bc2-bots`, `bf3-bots`, `bf4-bots`, `bfh-bots`) are separate services that duplicate the base server of the same game but with bots. They have their own Auto-start checkbox: selected bot servers start with the “Start servers” and “All + portal” buttons (and on launcher auto-start); from the card they are started with “Start” or “Start all with bots”. In the bot server card you can choose a bot mod: the list is built from the `Bots\<mod>\mod.json` manifests (for BF4, for example, `Battl4Bots beta (SanDiegoLAN)` and `Battl4Bots 13.12.26` are available). On selection the mod files are copied into the server folder (replaced files are kept next to them as `.launcher-bak`, the `BotMod` settings folder is not overwritten), so the servers of that game must be stopped. To add or update a mod, copy its folder into `Bots\` with a `mod.json` file (no launcher rebuild required) or click `Install mod…`; then select the new mod in the list or click `Check for updates` → `Update` (that game's servers must be stopped). Existing `BotMod` settings are not overwritten on update. A mod can be installed with `Install mod…` (a folder or ZIP archive — the launcher creates `mod.json` itself), and `Check for updates` lists newer versions in `Bots` and mods whose files are not installed or were updated (older versions are not offered). When switching mods, DLLs of the previous mod that are not part of the new one are removed (or restored from `.launcher-bak`), and a snapshot is saved to Settings → History (“before mod change”). After a bot server starts the card shows “mod loaded” or “mod not loaded” (also logged); the `Bot mods` block was added to the diagnostics report. The card has two folder buttons: “Mod folder” opens the selected mod's package folder in `Bots\<mod>`, and “Settings folder” opens its live settings (`BotMod`, `phoenix.ini`, `Thugbot.ini`); for BF3 and BF4 the settings folder is shared — `BotMod`. There is also an “Install files” button when the tag shows “mod not installed”.

If a regular server and a bot server of the same game use the same ports (for example, “Battlefield 4 Server 1” and “Battlefield 4 (bots)”), they cannot run at the same time: the occupied server's card shows a yellow “port conflict” status explaining which server holds the port. Click `Start` on the server you need and confirm `Stop and start`: the launcher stops the other server gracefully, switches the bot loader and starts the selected server.

## 5. Configuring game servers

Click `Configure` on a server card — the “Server settings” window opens.

- **Server**: name, description, max players, Hardcore. BF4 also has “Allow commander” and “Allow spectators”, Hardline has “Allow hacker”, BC2 has “Vietnam mode”.
- **Presets** `Normal` and `Hardcore` fill the options in one click; after applying a preset, review the fields and click `Save`.
- **Tick rate** (BF4 and Hardline): 60 Hz is standard, 120 Hz is the high update rate. It is stored in the shared `Win32Game.cfg` and applies to all servers of that game — restart them.
- **XP and weapon unlocks**: XP multiplier (BF3, BF4, Hardline — x1 or x2; BC2 — Normal, x2 or x5), “All Unlock”, “UL Ammo”, “UL Mags”. XP and unlocks live in the game's shared files (`server.xml`; `startup-00.fbrb` for BC2) and take effect after the game servers are restarted. With a multiplier above x1 the launcher extends the XP schedule automatically so it is active now.
- **RCON (admin) password**: 4–32 characters, Latin letters, digits, `_` and `-` only. The `Show` and `Generate` buttons help set it. The password is written to `Startup.txt` (`admin.password`) and the batch file (`ADMINPASSWORD`) and takes effect after the server restarts.
- **“Apply these rules to all … servers (N total)”** — copies rules, tick rate, XP, unlocks, player count and RCON password to the other servers of the same game. Server names and descriptions stay unchanged.
- `Export…` and `Import…` save and load settings as a JSON file — handy for moving to another computer or keeping a backup.
- `Save` writes only the files that changed; before each file is modified a `*.launcher-bak` copy is created. If nothing needs changing, the launcher reports “No changes”.

Note: `Startup.txt` and batch files are individual per server, while XP, tick rate, unlocks and the BC2 emulator config (`BFBC2-EMU\config.ini`) are shared by all servers of the game. Restart the servers of that game after saving.

**Bot settings** (bot servers only): the `Configure` window shows a section for the selected bot mod. For BC2 (Project Phoenix) it edits `phoenix.ini`: bot difficulty and accuracy, respawn delay, vehicles, helicopters, reviving, chat, Rush objectives. For BF3 (AltBotMod) it edits `BotMod\enhanced_<port>.ini`, which overrides `enhanced.ini` for this server only: difficulty, aggression, damage, classes, routes, vehicles and aircraft, learning and Live map; saving also writes `ehreload` to `BotMod_<port>.cmd` so a running server re-reads its settings. For Hardline (Thugbot) it edits `Thugbot.ini` in the server folder: difficulty, aggression, defending share, full combat, cover peeking, vehicles and helicopters, vehicle damage, aim learning, chat; saving writes `ini` to `Thugbot_cmd.txt`. Changes are saved with a `.launcher-bak` backup and a Settings history snapshot; on BC2 the new values are read when the bots attach next (restart the bot server).

## 6. RCON console and MapList

The `RCON and maps` section works with BF3, BF4 and Hardline (RCON is not available for BC2 in the launcher).

The “Server status” card shows the current map and mode, player count, rotation position, next map and round time, plus the player list. `Next map`, `Restart round` and `End round` send `mapList.runNextRound`, `mapList.restartRound` and `mapList.endRound`; `Refresh` re-reads the state.

The `Auto-refresh (7 s)` checkbox polls the server every 7 seconds while the `RCON and maps` section is open; the time of the last update is shown under the status line (`updated 18:42:10`). When the map changes on the server, the launcher shows a “Map changed” notification and writes a line to the RCON console and the log. Every 7 seconds the launcher also watches the MapList file on disk: if it was changed externally (manually or by another tool) and the editor has no unsaved edits, the list is reloaded; on a running server it is applied immediately with `mapList.load`. If the editor has unsaved edits, the launcher warns about it in the RCON console instead of overwriting the list.

The “Quick commands” block under the console:

- the “Message to all players” field and `Announce to all` send a message to everyone via `admin.say <text> all`;
- the “Player:” field — pick a name from the players on the server or type it manually; `Kick`, `Ban` and `Kill` send `admin.kickPlayer`, `banList.add name <name> perm` followed by `banList.save`, and `admin.killPlayer`. Ban asks for confirmation;
- `Next map` — `mapList.runNextRound`;
- `Reload MapList (mapList.load)` reloads `MapList.txt` from disk on the server: first the launcher reloads the file itself, then sends `mapList.load` and refreshes the state;
- `Save MapList (mapList.save)` saves the current server map list to disk;
- “New RCON password” and `Change RCON password` validate the password (4–32 chars: letters, digits, `_` and `-`) and save it to `Startup.txt` (`admin.password`) and the batch file (`ADMINPASSWORD`) via Server settings with a `.launcher-bak` backup and a settings history snapshot. If the server is running, the launcher immediately tries to apply `admin.password` and checks the login with the new password; if the server rejects the command, the files are left unchanged and an error is shown. After changing the password on a running server, restart it so the new password also works after the restart; for a stopped server the password takes effect on the next start.

- Pick a server under “Server:” and click `Test RCON` — the launcher connects to `127.0.0.1` with the password from the server batch file and sends `serverInfo`.
- Type a Frostbite command in the “Command” field (without a leading slash) and click `Send`. Examples: `serverInfo`, `vars.maxPlayers 64`, `mapList.list`, `mapList.runNextRound`.
- `admin.shutDown` (like `shutdown`) stops the server. The launcher itself uses `admin.shutDown` for a graceful stop.
- RCON changes affect the running server; for permanent values use “Server settings” or `Startup.txt`.

**MapList.** The MapList editor sits below the RCON console:

- pick a server — its maps are loaded into the list with names, modes and slot numbers (for example, “1. Siege of Shanghai — Conquest Large ×2”);
- to add a map, pick it in the “Map:” list, the mode in “Mode:”, the round count (1–99) and click `Add`;
- rows can be dragged up and down with the mouse; `Up` and `Down` change the order, `Duplicate` inserts a copy of the selected row right below it;
- “Rounds: ×N” and the `−` / `+` buttons change the round count of the selected map;
- `Remove` deletes the selected row;
- the “• current” and “→ next” markers next to rows show the current and next map in the server rotation while the editor matches the server rotation and has no unsaved edits;
- `Make next` and `Play now` work with a running server over RCON: when the editor matches the server rotation, the map is set by its index (`mapList.setNextMapIndex`, without starting for Make next); otherwise by map/mode pair (added to the rotation when missing). `Play now` then starts `mapList.runNextRound` immediately;
- `Reload` re-reads the file from disk, `Save MapList` writes the changes (the previous file is copied to `MapList.txt.launcher-bak`; if nothing changed, you will see “MapList unchanged”);
- if `MapList.txt` was changed externally and the editor has unsaved edits, the launcher warns once in the RCON console; `Reload` loads the file from disk;
- the server reads `MapList.txt` on start and on map change; to apply a new list without restarting, click `Save MapList`, then `Reload MapList (mapList.load)` or use the Make next / Play now buttons.

## 7. Client files — making the game connect to the servers

For the game to use the local Blaze, its folder must contain the files from the collection's `client files\<game>`: `BFUlauncher.exe`, `dinput8.dll`, `Core\winhttp.dll`, `*.par` and libraries. Without them, connecting to BF3 shows `Alert ERR DISCONNECT BLAZE 1 1 1`.

Note: for BF3, BF4 and BF Hardline, only client versions released before EA's 10 December 2026 update are supported. Clients updated on 10.12.2026 or later are incompatible with the build's files and will not connect to local Blaze — do not update the game or use a client of a supported version. The 10.12.2026 update does not affect BC2 (BC2LAN) and MOHW.

1. Open `Settings` → “Client files”.
2. Pick the game from the list (`bf3`, `bf4`, `bfh`, `mohw`).
3. Click `Browse…` and choose the installed game folder (where the game exe is).
4. Click `Check files`: the launcher shows the summary “Files: N, missing: M, outdated: K” and the state list — “missing: …”, “update: …”, “ok: …”.
5. Click `Copy client files` and confirm. Existing differing files are kept next to it with the `.launcher-bak` suffix; `.pdb` files and old backups are not copied.

For other computers on the local network: copy the `client files\<game>` folder there (or the whole BF-Portable collection) and copy its contents into the game folder, or repeat the same steps in the launcher on that PC. You can also click `Check on another PC…` and enter the network path to the game folder (for example, `\\GAME-PC\Battlefield 4`): `Check` compares the files by SHA-256, `Copy here` copies the files from this PC into that folder (write access required), and if the other PC has no client files, copy the link like `http://<this PC IP>/download/BF3-Client.zip` and download the archive via Battlelog. After updating the collection, repeat the copy. The client files can also be downloaded from the Battlelog portal: “Downloads” → `BC2-Client.zip`, `BF3-Client.zip`, `BF4-Client.zip`, `BFH-Client.zip`.

After copying, the launcher shows a reminder: for BF3 / BF4 / BF Hardline run `BFUlauncher.exe` from the game folder once — the client registers, and then the game can be launched from Battlelog (Join). For Battlefield Bad Company 2, open `bfbc2.ini` in the game folder and check the `host=` parameter — set it to the IP of the computer running the stand.

## 8. Stopping, auto-restart, tray, log and history

- **Stopping**: `Stop` on a card — one server; `Stop servers` — all game servers, the stand keeps running; `Stop stand` — the stand only; `Stop all` — both servers and stand. BF3, BF4 and Hardline stop gracefully: the launcher sends the RCON command `admin.shutDown`, waits for the process to exit (~7 s) and only then kills it if needed. BC2 is stopped by terminating its process.
- **Auto-restart**: if a game server exits unexpectedly, a “Server stopped” notification appears, the launcher restarts it and reports “Server restarted”. At most 3 restarts per 10 minutes; above that auto-restart is disabled and an “Auto-restart stopped” notification is shown. Turned off by “Auto-restart crashed game servers” in `Settings`.
- **Blaze login conflict**: if the server log contains `ERR_DUPLICATE_LOGIN` and no other game servers are running, the launcher restarts BlazeServer itself and retries the launch. If other servers are running, it asks you to stop them and start this server again or restart the stand.
- **Tray**: with “Minimize to tray when closing the window” ticked, the X button hides the window to the notification area. Tray icon menu: “Show window”, “Start all and open portal”, “Stop all”, “Exit”; clicking the icon opens the window. To close the launcher completely, use “Exit” in the tray menu.
- **Log**: in the `Log` section choose “Source:” — “Launcher log” or “Server log: <id>”; `Refresh` re-reads the selected source. The “Search log…” field keeps only lines containing the query (case-insensitive), `Copy` puts the shown lines on the clipboard, `Open file` reveals the log file in Explorer (for the launcher — `launcher.log`, for a server — its latest log).
- **Export and import settings**: `Settings` → `Export settings…` saves the IP, DNS, portal URL, language, launcher behavior, auto-start list, client file folders and selected bot mods to a JSON file (the collection folder path and profile are not transferred). `Import settings…` on another PC loads that file: the launcher shows a summary and asks for confirmation, keeping the current settings in `settings.before-import.json`. The previous version of `settings.json` is also kept next to it in `settings.backup.json` on every change.
- **Settings history**: `Settings` → “Settings history”. Before every save and restore the launcher snapshots the server's editable files into `<collection folder>\.launcher-backups` (up to 40 snapshots are kept). Pick a snapshot and click `Restore`, then confirm — the files return to that state; the current state is saved to history too, so the rollback can be undone. `Refresh` updates the list.
- **File backups**: next to every changed file (XAMPP and portal configs, `Startup.txt`, batch files, `server.xml`, `MapList.txt`, client files) a copy with the `.launcher-bak` suffix is kept.

## 9. Diagnostics and common problems

The `Diagnostics` section checks:

- **Collection ports** — free / held by our process / held by another process; a stuck process from the collection folder has a `Stop` button.
- **MySQL** — whether the port is open, whether login succeeds, the last lines of `mysql_error.log`; the `Fix MySQL` button (administrator rights required) backs up the databases, removes a stale `mysql.pid`, checks `my.ini`, restarts MySQL and verifies the databases.
- **Network and firewall** — the current IP, comparison with `config.cfg` (`localPlayer`, `externPlayer`), the `serverPath` path, the firewall rule status. The `Use current IP` and `Create firewall rules` buttons (UAC required) help LAN clients.
- Buttons `Check again` and `Copy report` (the report is copied to the clipboard). If port conflicts are found before starting the stand, the launcher warns you and asks whether to continue.

| Symptom | What to do |
|---|---|
| Connecting to BF3 shows `Alert ERR DISCONNECT BLAZE 1 1 1` | The game folder lacks the BF3 client files. `Settings` → “Client files” → `bf3` → game folder → `Check files` → `Copy client files`, then restart the game. |
| A card shows “file missing” | Wrong collection folder or the required files are absent. `Settings` → check “Collection folder” → `Save and detect`. |
| A card shows “Blaze: not logged in” | The server started but did not confirm the Blaze login. If no other game servers are running, the launcher restarts BlazeServer itself and retries. Otherwise click `Stop servers` and start the server again, or `Stop stand` → `Start stand`. See `Log` and the server log for details. |
| The log shows `ERR_DUPLICATE_LOGIN` | Blaze is held by an old login session. Click `Stop servers` and start the needed server again, or restart the stand. |
| “Port … held by another process” or MySQL does not start | `Diagnostics`: stop the process on the port (if it is yours), `Stop foreign MySQL`, `Fix MySQL`, then `Check again`. |
| Battlelog does not open | Make sure the stand is running (MySQL and Apache), click `Check again` in `Diagnostics`; the portal address is `http://localhost/`. |
| LAN clients cannot see the server | `Diagnostics` → `Use current IP` and `Create firewall rules` (confirm UAC); on client PCs copy the files from `client files\<game>`. |
| “File not found” or settings do not save | Check the “Collection folder” in `Settings`; use “Settings history” → `Restore` to roll back. |

## 10. Command line (optional)

`bf-launcher-cli.exe` repeats the launcher's main actions without a GUI. The collection path comes from `--root`, the `BF_LAUNCHER_ROOT` environment variable or the launcher settings.

```text
bf-launcher-cli.exe status
bf-launcher-cli.exe --root C:\BF-Portable2026 start bf4-1
bf-launcher-cli.exe start-servers
bf-launcher-cli.exe rcon bf4-1 serverInfo
bf-launcher-cli.exe stop bf4-1
bf-launcher-cli.exe clients-check bf3 "C:\Games\BF3"
bf-launcher-cli.exe restart bc2-bots
bf-launcher-cli.exe report C:\Temp\bf-report.txt
bf-launcher-cli.exe selftest
```

| Command | What it does |
|---|---|
| `detect` | Detects the stand contents and lists the services |
| `status` | Checks service status (processes and ports) |
| `check` / `apply` | Shows which XAMPP and portal configs need fixing; applies the fix with `.launcher-bak` copies |
| `start-stand` / `stop-stand` | Starts / stops the stand only |
| `start-servers` / `stop-servers` | Starts the ticked servers / stops all game servers |
| `start <id>` / `stop <id>` | Starts / stops one service (for example, `bf4-1`, `bc2-2`) |
| `restart <id>` | Stops and starts one service again (for example, `bc2-bots`) |
| `report [file]` | Diagnostics report (ports, network, MySQL) to a file or the screen |
| `start-all` / `stop-all` | Starts the stand and ticked servers / stops everything |
| `settings-get <id>` | Prints the server settings as JSON |
| `settings-export <id> <file>` / `settings-import <id> <file>` | Exports / imports server settings to a JSON file |
| `rcon <id> <command>` | Runs a Frostbite RCON command (BF3, BF4, Hardline) |
| `backups` / `restore-backup <id>` | Lists settings history snapshots / restores a snapshot |
| `clients-check <game> <folder>` / `clients-copy <game> <folder>` | Checks / copies client files (`bf3`, `bf4`, `bfh`, `mohw`) |
| `selftest` | Smoke test of settings and backups on a temporary copy of the configs; live collection files are not changed |

## 11. Where things are stored

| Item | Path |
|---|---|
| Launcher settings and log | `%LOCALAPPDATA%\BF-Launcher-2026\settings.json`, `%LOCALAPPDATA%\BF-Launcher-2026\launcher.log` |
| Launcher settings backups | `%LOCALAPPDATA%\BF-Launcher-2026\settings.backup.json` (previous version), `settings.before-import.json` (before import) |
| Bot mod settings | BC2: `Bots\<mod>\phoenix.ini`; BF3: `BotMod\enhanced.ini` and `BotMod\enhanced_<port>.ini`; Hardline: `Battlefield_BFH_Server\Thugbot.ini` |
| Settings history | `<collection folder>\.launcher-backups\` |
| Backups of changed files | Next to the file: `*.launcher-bak` (for MapList — `MapList.txt.launcher-bak`) |
| Portal config | `<collection folder>\Xampp\htdocs\config.cfg` |
| BF4 / Hardline / BF3 servers | `<collection folder>\Battlefield_4_Server\Instance\Admin\Startup.txt` (same for `Battlefield_BFH_Server`, `Battlefield_3_Server`; further instances use `Instance2`, `Instance3`, `Instance4`) |
| BC2 servers | `<collection folder>\Battlefield_bc2_Server\Instance\AdminScripts\Startup.txt`, `Instance\ServerOptions.ini`, `Instance\maplist.txt` |
| MapList BF4 / Hardline / BF3 | `<collection folder>\Battlefield_4_Server\Instance\Admin\MapList.txt` (same for the other games and instances) |
| Client files | `<collection folder>\client files\bf3` (also `bf4`, `bfh`, `mohw`) |
| Game server logs | `<collection folder>\Battlefield_4_Server\Instance\Logs\RuntimeLog_*.log` (same for BF3, Hardline and other instances) |
