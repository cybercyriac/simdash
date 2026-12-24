# simdash

**English** | [Español](README.es.md)

**Assetto Corsa** (and **Forza Horizon**) dashboard and button box on your phone. A small program on the PC (`simdash.exe`) reads the game's telemetry and serves a web page on your home network. It presses keys when you tap the phone's buttons, lets you control the PC's music, mirrors a part of the PC screen (the rear-view mirror) to the phone and drives **OBS** (clips, recording, scenes, mic) without letting go of the wheel.

| Drive | Buttons |
|---|---|
| ![Drive](docs/capturas/1-conduccion.png) | ![Buttons](docs/capturas/2-botonera.png) |
| **Telltales on** (hazards, wipers, ABS working) | **Music** |
| ![Telltales](docs/capturas/3-testigos.png) | ![Music](docs/capturas/4-musica.png) |
| **Mirror** (demo) | **Adjusting the mirror area** |
| ![Mirror](docs/capturas/5-retrovisor.png) | ![Adjust area](docs/capturas/6-ajustar-zona.png) |
| **Settings** | **Waiting for the game** |
| ![Settings](docs/capturas/7-ajustes.png) | ![Waiting](docs/capturas/8-espera.png) |
| **OBS** (demo: recording, replay buffer on) | **OBS clip with the replay buffer off** |
| ![OBS](docs/capturas/obs/1-obs.png) | ![Replay buffer off](docs/capturas/obs/2-replay-apagado.png) |

Built for **classic AC + Content Manager + Custom Shaders Patch (CSP)**, with **No Hesi** servers in mind (traffic, highways, street cars with lights, indicators and wipers). It works the same in any session, online or offline. **Forza Horizon** works too, through its Data Out telemetry, with fewer details: see [Forza Horizon](#forza-horizon).

---

## What you need

- A PC with **Windows 10/11** and Assetto Corsa with Content Manager and CSP.
- Or **Forza Horizon** (4, 5 or 6) / Forza Motorsport with **Data Out** turned on (see [Forza Horizon](#forza-horizon)).
- An **Android phone with Chrome**, on the **same Wi-Fi/network** as the PC.
- Nothing else: `simdash.exe` is self-contained (no .NET install needed).

## Getting started

New to all this? The [Windows setup guide](docs/windows-setup.md) goes through every step (download and hash, SmartScreen, firewall, network, certificate on Android and iPhone, CSP app, Content Manager keys with a wheel, OBS, start with Windows) and the common problems.

1. **Download** `simdash.exe` from the [latest release](https://github.com/cybercyriac/simdash/releases/latest) and put it in a folder of your own, for example `C:\simdash\`. Next to it, it creates `simdash.json` (keys and options) and `simdash-datos\` (its HTTPS certificate).
   *Optional, check it is the real one*: each release lists the exe's SHA-256. In PowerShell, `Get-FileHash .\simdash.exe` must print the same. Releases after v0.6.0 are built by GitHub Actions and carry a signed provenance attestation: see [Verifying the download](#verifying-the-download). Or don't trust the exe at all and build it yourself from the release tag (see [Development](#development-without-windows)).
2. **Open it** with a double click. The exe is not signed, so Windows SmartScreen may say "Windows protected your PC": *More info → Run anyway*.
3. **Firewall**: the first time, Windows asks whether simdash may use the network. Tick **only "Private networks"** and accept.
   - If it did not ask, or the phone cannot connect, open a console in the folder and run `simdash --firewall`. It asks for admin rights and creates **one** rule: *inbound, TCP, ports 8080 and 8443, private profile only, only for this simdash.exe*. Nothing is opened on public networks or for other programs. To remove it: `netsh advfirewall firewall delete rule name="simdash"`.
   - The PC's network must be set to **private**: *Settings → Network & Internet → (your Wi-Fi or Ethernet) → Properties → Network profile type: Private*.
4. **Scan the QR code** shown in the console with the phone's camera (or type the address, `http://192.168.x.x:8080/`). On the PC there is a big QR at `http://localhost:8080/qr`.
   The first time, the phone is **view only** until you pair it: tap **Pair** and type the 6-digit code the console shows (see [Pairing and security](#pairing-and-security)).
5. **Turn the phone sideways** and tap the screen once: it goes full screen and stops the screen from turning off.
6. **Add it to the home screen**: Chrome's ⋮ menu → *Add to Home screen*. See [Installing it as a real app](#installing-it-as-a-real-app) to open it without the browser bar.
7. **Start a session** in Content Manager. The phone comes to life by itself.

The simdash console logs what is going on: AC connected, car and track, phones connected, CSP app detected…

> **Important:** keys go to the **active window**. AC has to be in the foreground (which it normally is while you drive). If you click on the simdash console or another window, the buttons will press keys there.

### Verifying the download

The attestation proves that this exact `simdash.exe` was built by this repository's [Release workflow](.github/workflows/release.yml) from its public code, and not on someone's PC. Releases up to v0.6.0 were built by hand and do not have one. With the [GitHub CLI](https://cli.github.com) installed and signed in (`gh auth login`), in the folder of the exe:

```sh
gh attestation verify simdash.exe --repo cybercyriac/simdash
```

It must say `Verification succeeded!`. If it fails, do not open the exe: download it again from the releases page and, if it still fails, report it (see [SECURITY.md](SECURITY.md)). The attestation says where the exe comes from; it is not a Windows signature, so SmartScreen may still warn.

## The CSP app (light and indicator telltales)

AC's shared memory (the one SimHub, CrewChief and others use) says nothing about lights, high beams, indicators, hazards or wipers. Only CSP knows that. So simdash ships a tiny CSP app, **SimDash**, that reads your car's state and passes it to simdash.exe:

- On start, simdash **copies it by itself** to `assettocorsa\apps\lua\SimDash` if it finds AC in Steam (or in `"carpetaAC"` in `simdash.json`). If it cannot find it, it leaves it in `app-csp\SimDash` next to the exe so you can copy it to `assettocorsa\apps\lua\` yourself.
- **You do not need to open it**: it loads with AC. To check it, in game open CSP's app bar → *SimDash*: it shows "Sending to simdash" and which lights it sees.
- If it is not in the bar, check that CSP Lua apps are enabled (Content Manager → Settings → Custom Shaders Patch → GUI).
- Everything else works without it; only the light/indicator/wiper telltales stay off, and the phone's Settings (⚙) says so.

## Forza Horizon

simdash also reads **Forza Horizon** (and Forza Motorsport) through the game's **Data Out** option: the game sends its telemetry over UDP to an IP and port, and simdash listens there. The phone page, themes, languages, buttons and OBS work the same as with AC. A small **AC / FORZA** chip next to the car name says which game is being read.

![Forza on the phone: a real FH6 capture played back](docs/capturas/forza/1-conduccion.png)

> **Checked with a real capture of Forza Horizon 6** (PC Xbox/Game Pass version): 324-byte packets with the layout of the official documentation (sources below); the capture is a test fixture. FH6 sends `IsRaceOn = 0` while you drive outside a race (free roam), so simdash only treats a packet as "not driving" when the engine is stopped and the car does not move. The reader stays tolerant: it picks the format by the **packet length** (232 bytes "Sled", 311 Forza Motorsport 7 "Dash", **324 Forza Horizon 4/5/6**, 331 Forza Motorsport 2023 "Dash"). Any other length is read with whichever layout makes sense (it checks that the speed, fuel and tyre values are plausible) and the console logs it **once**: `Forza: paquete de N bytes, una longitud que simdash no conoce…`. If you see that line, please [open an issue](https://github.com/cybercyriac/simdash/issues/new/choose) with the number.

### In the game

1. *Settings → HUD and Gameplay* (Forza Motorsport: *Gameplay & HUD → UDP Race Telemetry*).
2. **Data Out**: On. **Data Out IP Address**: `127.0.0.1`. **Data Out IP Port**: `5301`.
3. **Data Out Packet Format** (only Forza Motorsport asks): **Dash**. Forza Horizon has a single fixed format. With "Sled" there is no gear, pedals, laps or fuel, and the phone says so.
4. Drive. Forza only sends data **while you drive**: in menus, pause, replays or rewind it sends nothing. The phone then says Forza is in a menu, and the Forza buttons stay on screen for moving through the menus.

The simdash console says `Forza: llega Data Out a 127.0.0.1:5301 (324 bytes, formato Forza Horizon)` when the first packet arrives, and then the car (`Forza: coche S1 865 · #2187 …`).

**Why port 5301 and not the usual 5300**: the official Forza Horizon 6 documentation asks to avoid ports 5200–5300, because the game binds its own outgoing socket somewhere in that range. If you already use another port (SimHub, another app…), change it in both places: the game and `simdash.json`.

### In `simdash.json`

```json
"juego": "auto",
"forza": { "activo": true, "ip": "127.0.0.1", "puerto": 5301, "reenviar": "", "volcarPaquetes": 0 }
```

- `"juego"`: `"auto"` (default) reads Forza while its packets arrive (and for 5 s after they stop) and Assetto Corsa otherwise. While the Forza game is **open** (FH4/FH5/FH6, FM7, FM 2023) Forza stays the active game even with no data, in menus or pause: the phone keeps the Forza buttons and says Forza is in a menu. It goes back to AC when AC sends data or Forza is closed; each change is written to the [log](#log); `"ac"` only AC (the UDP port is not even opened); `"forza"` only Forza. For one run: `simdash --juego forza`.
- `"forza"` → `"activo"`: `false` stops listening to Forza in automatic mode.
- `"forza"` → `"ip"`: `127.0.0.1` when the game runs on this PC. Forza on another PC or on an Xbox: put `"0.0.0.0"` here, the PC's IP in the game, and allow the port in the firewall (below).
- `"forza"` → `"puerto"`: the same port as in the game.
- `"forza"` → `"reenviar"`: `"IP:port"` to forward every packet to, unchanged (for example `"127.0.0.1:5302"`), so another telemetry app can run next to simdash: the game only sends to one place. Empty (default) = no forwarding. simdash refuses its own port, which would loop.
- `"forza"` → `"volcarPaquetes"`: save the first N packets with the car moving (see [Sample dump](#sample-dump-what-forza-really-sends)). `0` (default) = off.

### Firewall and Microsoft Store version

- **Same PC (`127.0.0.1`)**: no firewall rule is needed; Windows does not filter local loopback traffic.
- **Forza on another device**: allow the UDP port on private networks, in an administrator console:
  `netsh advfirewall firewall add rule name="simdash forza" dir=in action=allow protocol=UDP localport=5301 profile=private`
- **Microsoft Store / Game Pass version**: Store apps are not allowed to send to `127.0.0.1` unless they are exempted. If the console never says `Forza: llega Data Out…`, run in an administrator PowerShell:

  ```powershell
  Get-AppxPackage *Forza* | Select-Object Name, PackageFamilyName
  CheckNetIsolation LoopbackExempt -a -n="<the PackageFamilyName from the line above>"
  ```

  The Steam version does not need this.

### What works with Forza, compared with AC

| | Assetto Corsa | Forza |
|---|---|---|
| Speed, gear, RPM | yes | yes |
| Shift lights | car's limiter (CSP app) or AC's maxRpm | the car's real maximum from the packet (`EngineMaxRpm`) |
| Throttle and brake bars | yes | yes |
| Handbrake | — | telltale |
| Lap, last and best time, laps, race position | yes | yes (in races; in free roam they are usually 0) |
| Live delta | yes (computed) | no: Data Out does not say where you are on the lap. In its place, the **Power** box: power (hp, or kW: tap the box), torque, turbo boost and a bar against the highest power seen with this car |
| Fuel | litres, L/100 km, laps left | **% of the tank**, %/100 km and %/lap (if the event uses fuel) |
| Tyre temperatures | yes | yes (Forza sends °F; shown in °C) |
| Tyre pressures | yes | **no: Data Out has no tyre pressure field** (it does not come as 0, it does not exist). In its place, under each temperature: the tyre's **slip** (`TireCombinedSlip`: 0 = full grip, 1 = at the limit; amber from 0.6, red from 1), and a bar on the outer side with its **suspension travel** (red when it bottoms out). The phone says so once with a message |
| Brake temperatures | yes | no |
| Steering and clutch | — | a strip cell: a steering bar from the centre and a clutch bar |
| G-meter | yes | yes |
| Light, high beam, indicator, hazard, wiper, pit limiter, TC/ABS telltales | yes (CSP app) | no: hidden. Instead the strip shows class/PI, handbrake, steering/clutch and drivetrain |
| Car name, track, car/brand theme | yes | no: Data Out only gives a car number (`CarOrdinal`), class and PI. simdash has no table of Forza cars, so the theme is the default one, or the one you pick; **Pin to this car** remembers it per car number |
| Buttons (keys), music, mirror, OBS | yes | yes. The buttons are a **separate list with Forza Horizon 6's stock keys**: see [Forza buttons](#forza-buttons) |

Try it without the game: `simdash --demo-forza` (the demo car, written as a 324-byte Forza Horizon packet and read back with the same reader; slip, suspension, power and steering are made up from the demo's G and pedals).

### Sample dump: what Forza really sends

To see what a game sends without taking the port away from simdash (only one program can listen on it), simdash can save raw packets itself:

- `simdash --volcar-forza` saves the first **600** packets (about 10 s) with the car moving; `simdash --volcar-forza 2000` saves 2000. The same as `"forza"` → `"volcarPaquetes"` in `simdash.json`. Menu packets (all zero) are counted but not saved.
- They go to `simdash-datos/forza-muestras-DATE.bin` (per packet: 2 bytes with its length, little-endian, then the packet as it came), and next to it a `.txt` **field summary**: for each field, in how many packets it was not 0 and its minimum and maximum. The console says when it is done.
- `simdash --forza-resumen file.bin` prints the summary of a dump without starting anything else.
- `simdash --reproducir-forza file.bin` **plays a dump back** in a loop, each packet at its own time, as if it came from the game (through the same reader; buttons do not press keys). To try the phone, the [Drift](#drift) screen above all, and to take screenshots with real data without the game open.
- To use another app at the same time, see `"reenviar"` above.

What a real Forza Horizon 6 capture had (60 packets at the start of a race, class A 700 AWD V8; the test fixture):

| Comes with real values | Always 0 in that capture |
|---|---|
| `IsRaceOn`, RPM (current, max 5200, idle 900), acceleration and velocity (X/Y/Z), angular velocity, yaw/pitch/roll | `WheelOnRumbleStrip`, `WheelInPuddleDepth`, `SurfaceRumble` (no kerbs or puddles there) |
| Per wheel: suspension travel (normalized and in metres), slip ratio, slip angle, combined slip, wheel speed | `SmashableVelDiff`, `SmashableMass` (nothing smashed) |
| Car number, class, PI, drivetrain, cylinders, `CarGroup` | `BestLap`, `LastLap`, `LapNumber` (first lap) |
| Position (X/Y/Z), speed, power (634–692 kW), torque (1445–2172 N·m), tyre temperatures (°F), boost (30 psi), fuel (1.0), distance | `Brake`, `Clutch`, `HandBrake` (not pressed) |
| Current lap and race time, race position, throttle, gear, steering, `NormalizedDrivingLine` | `NormalizedAIBrakeDifference` |

Menu packets in FH6 are all 0 except `TimestampMS`. **No tyre pressure**: the format has no such field in any Forza game.

### Forza buttons

With Forza, the **Buttons** screen shows its own list, `"accionesForza"` in `simdash.json` (same format as `"acciones"`, which stays for AC). The phone switches list by itself when the game being read changes. A `simdash.json` from before this list gets it added with the defaults the first time simdash starts (the console says so; like any save from the phone, the file loses its comments).

The defaults are the **Forza Horizon 6 stock keyboard keys**, from [techwiser.com/forza-horizon-6-controls](https://techwiser.com/forza-horizon-6-controls/) (FH6, May 2026). Check them in the game in **Settings → Controls → Remap**: if you changed one, put your key in `"teclas"`.

| Button | `id` | FH6 key | Mode |
|---|---|---|---|
| Horn | `claxon` | `H` | hold |
| Rewind | `rebobinar` | `R` | hold |
| Ping / ChaseBreaker | `ping` | `R` | tap |
| Camera | `camara` | `Tab` | tap |
| Look back | `mirar_atras` | `Down` (↓) | hold |
| Look left / right | `mirar_izq`, `mirar_der` | `Left` / `Right` (← / →) | hold |
| Handbrake | `freno_mano` | `Space` | hold |
| Photo mode | `modo_foto` | `P` | tap |
| Map | `mapa` | `M` | tap |
| Mini leaderboard | `mini_clasificacion` | `L` | tap |
| Telemetry | `telemetria` | `T` | tap |
| Previous / next telemetry | `telemetria_ant`, `telemetria_sig` | `PageDown` / `PageUp` | tap |
| ANNA | `anna` | `C` | tap |
| Forza Link | `forza_link` | `V` | tap |
| Option 1–4 (ANNA / Forza Link) | `opcion_1` … `opcion_4` | `1` … `4` | tap |
| Convertible roof | `capota` | `G` | tap |
| Next / previous station | `radio_sig`, `radio_ant` | `Oemplus` (=) / `OemMinus` (-): the two keys left of Backspace | tap |
| Activate | `activar` | `Enter` | tap |
| Back / Pause (menus) | `menu_esc` | `Escape` | tap |
| Space (menus) | `menu_espacio` | `Space` | tap |
| Up / Down / Left / Right (menus) | `menu_arriba`, `menu_abajo`, `menu_izq`, `menu_der` | `Up`, `Down`, `Left`, `Right` | tap |
| Custom 1–3 | `personalizado_1` … `personalizado_3` | *(none)* | tap |

- **Menu buttons** (Esc, Space and the four arrows, shown as `ESC`, `␣` and arrows) move through Forza's menus, where it sends no telemetry. While the Forza game is open, the phone keeps the Forza buttons even with no data (see `"juego"` above). A `"accionesForza"` from an earlier version gets the ones it is missing added at the end when simdash starts; the ones you already have (same `id`) are not duplicated. To hide one, use `"visible": false`: a deleted one comes back.
- Rewind and Ping share `R`, as in the game: what it does depends on the moment.
- FH6 has no stock keyboard key for **lights** or **GPS**, so they are not in the list. The three **Custom** slots have no key: bind a free key in the game (F13–F24 do not exist on a real keyboard and never clash; click the slot in *Remap* and tap the phone button, as with Content Manager) and write it in `"teclas"`.
- **Keys by position.** Forza reads the physical key (the scancode), not the character it types. So the Forza list presses each key **where it sits on a US keyboard**, whatever your layout: `Oemplus` (`=`) and `OemMinus` (`-`) are the two keys left of Backspace, also on a Spanish keyboard, where they type `¡` and `'`. That is `"forza"` → `"teclasPorPosicion": true` (default). With `false`, each key is the one that types that character with your layout, as in the AC list.
- Arrows, Space and Enter may also drive menus or the car in your setup: if a button does something you did not want, change its key in both places.

**Does a Microsoft Store / Game Pass game receive simulated keys?** simdash presses keys with `SendInput` and **scancodes**, which Windows delivers like a real keyboard. Checked on Windows 11 with a test window that reads the keyboard through **GameInput** (the input API of Store/Game Pass games) and through Raw Input: every key of the Forza list arrives with its scancode (arrows and Page Up/Down with their `E0` prefix), the same as a real keyboard. That proves the keys reach GameInput; that FH6 acts on them is checked in the game: open the map with the **Map** button. Every press is written to the [log](#log) with the window it went to, so if a button "does nothing", the log says whether the key left simdash and where it went. Known limits:

- Keys go to the **window in front**: Forza must have focus (the phone never takes it, but alt-tabbing does).
- Windows does not let a normal program send keys to one running **as administrator**. Store games do not run that way; if you started Forza elevated, start simdash the same way.
- Some menus react to the key **when released**: taps last `"pulsacionMs"` (70 ms); raise it if a menu misses taps.

**Virtual gamepad: only as an alternative.** The `"boton"` of the [virtual gamepad](#virtual-gamepad-optional) also works in `"accionesForza"`, but it is **not the default and not recommended with a wheel**: Forza switches its active device to the gamepad the moment it sees a gamepad button, and can change the control profile in the middle of a drive (wheel settings, deadzones, force feedback). The keyboard lives alongside the wheel without that problem. Use the gamepad only if you drive with a gamepad anyway, or if a key really does not reach your game.

### Sources of the packet format

- [Forza Horizon 6 "Data Out" Documentation](https://support.forza.net/hc/en-us/articles/51744149102611) (official): 324 bytes; after `NumCylinders` it adds 12 Horizon bytes (`CarGroup`, `SmashableVelDiff`, `SmashableMass`), then the "Dash" block; no `TireWear`/`TrackOrdinal`; avoid ports 5200–5300.
- [Forza Motorsport "Data Out" Documentation](https://support.forza.net/hc/en-us/articles/21742934024211) (official): "Sled" and "Dash" formats, field by field.
- [geeooff/forza-data-web](https://github.com/geeooff/forza-data-web) (open source, Apache-2.0): packet lengths 232/311/324/331, the 12 Horizon bytes at 232–243, gear 0 = reverse and 11 = neutral, Horizon classes D…X.
- [Forza forum: Data Out telemetry variables and structure](https://forums.forza.net/t/data-out-telemetry-variables-and-structure/535984): the FH4/FH5 packet, including a 323-byte FH5 variant.

### To check with the real Forza Horizon 6

Confirmed with the real capture: 324 bytes, the Dash block at byte 244 (its speed matches the speed vector), engine maximum RPM, gears, pedals 0–255, race position, lap/race time, and class index 3 = A for PI 700 (FH6 has D, C, B, A, S1, S2, R and X; simdash reads index 6 as R, or X with PI 999 as in FH4/FH5). Still to check: the reverse/neutral gear numbers (0 and 11 in FH4/FH5), the tyre temperature unit (the capture's 109–125 at the start of a race fits °F), whether fuel goes down, last/best lap after a full lap, and the loopback exemption for the Store version.

## The screens

Switch screens by **swiping** sideways or tapping the **tabs** at the top (01 Drive, 02 Drift, 03 Buttons, 04 Music, 05 Mirror, 06 OBS). The cog opens Settings and the bars icon opens the theme picker.

### Drive

- **Shift lights** at the top: green, amber and red as the revs rise; all **flashing blue = shift now**. The gear turns blue at the same time (and red if you are on the limiter). The shift point is set in `simdash.json` → `"lucesCambio"` (`"inicio"` and `"cambio"`, as a fraction of max RPM). Max RPM comes from the car's real limiter (via the CSP app) or, failing that, from AC.
- **Centre gauge**: RPM, **gear** and **speed**. On the sides, **brake** (left) and **throttle** (right) bars.
- **Tyres**: core temperature (colour: blue cold, green in the window, amber/red over) and **pressure** (tap the panel to switch between psi and bar). Below, a **G-meter**. With Forza, which sends no pressure, the slip and suspension travel of each tyre instead (see [Forza](#what-works-with-forza-compared-with-ac)).
- **Delta** to your best lap (with Forza: power, torque and boost instead), current lap time, last, best and lap count. Classic AC does not provide a delta: simdash computes it against your best lap at the same point of the track, so it appears after **one full lap from the line** (the out lap does not count). No Hesi has no laps, so there you will see "—"; fuel is what matters there.
- **Fuel**: litres, tank bar, **consumption in L/100 km and range in km** (the number that matters on the highway) and, if you are lapping, litres per lap and laps left.
- **Telltales** at the bottom: indicators (blinking in time with the car), low beams, high beams, fog/extra A, hazards, wipers (with their speed), pit limiter, TC and ABS (grey = on and waiting, amber = working now; the number is the level).

### Drift

Made for a glance while you drive, Forza Horizon 6 first: big numbers and colours, nothing to read. Same look as Drive (panels with cut corners, the theme's colours and numbers), in landscape and **upright** (phone standing next to the wheel).

![Drift screen](docs/capturas/drift/1-drift.png)

| Upright | Summary, upright | Spin, upright |
|---|---|---|
| ![Drift upright](docs/capturas/drift/1-drift-v.png) | ![Summary upright](docs/capturas/drift/4-resumen-v.png) | ![Spin upright](docs/capturas/drift/5-trompo-v.png) |

More: [short of countersteer](docs/capturas/drift/2-corto.png), [past the zone](docs/capturas/drift/3-pasado.png), [summary and bests](docs/capturas/drift/4-resumen.png), [spin warning](docs/capturas/drift/5-trompo.png), [grip snap](docs/capturas/drift/6-latigazo.png) (all with the Forza demo, `--demo-forza`) and [a real FH6 capture played back](docs/capturas/drift/0-fh6-real.png) (`--reproducir-forza`; that capture drives straight, so 0°). The screen before this redesign (0.6.0) is in [docs/capturas/drift/antes](docs/capturas/drift/antes).

- **Drift angle**, big in the centre, with a half-circle gauge of segments like the rev counter: the bands are tinted (dark under the good zone, **green in the good zone**, 25–50° by default, **red past it**) and light up from 0° to the current angle in the colour of the zone you are in. The white mark is the car's nose compared with where it is going; under the number, the good zone.
- **Countersteer**, the bar in the bottom strip: the **white** mark is your wheel, the **green** box is the ideal for this angle. The space between them turns **amber when you are short** of countersteer and **blue when you are past it**.
- **Throttle** (green) and **handbrake** (red), segmented bars like the fuel bar, under the rear tyres. AC has no handbrake in its shared memory: that bar stays dim.
- **Rear tyres** (panel on the left, the Tyres tiles round the little car): how much each one slides (1.0 = at the limit). Grey = grip, amber = at the limit, the theme's accent colour (orange by default) = sliding. When they **grip again all of a sudden** while you are still sideways, they flash **cyan** with a cyan frame around the screen: the car is about to snap back.
- **Spin warning**: the whole screen flashes **red** (and the phone vibrates) when the car rotates faster than your countersteer can catch.
- **After each drift**: *Last drift* on the right shows its **peak angle**, **duration** and a **green tick if it was clean** (no spin warning, no grip snap, not past the good zone) or a **red cross**, with a 0–90° bar that marks the good zone. While drifting it shows the drift going on. Below, under *Best*, the best clean drift of the **session** (since the page was opened) and of **today** (kept on the phone until midnight), as peak angle · duration, in purple like the best lap. A purple number and *New best* mean the last one was a new best.

**Settings → Drift** (per phone): the good zone (from–to, in degrees), the car's **steering lock** in degrees (Forza does not send it; 45° is a fair default, drift builds go to 60° or more) and *Reset session*. The screen can be turned off per phone like any other (*Settings → Screens → Drift*): the PC then stops sending its data to that phone.

How it is worked out (simple rules, so you know what you are looking at):

- **Angle** = `atan2(lateral, forward)` of the car's velocity in its own axes (Forza `VelocityX/Z`, AC `localVelocity`), in degrees. Under **20 km/h** it is 0 (standing or parking the velocity points anywhere; 3 km/h of hysteresis so it does not flicker), and it is smoothed with an 80 ms time constant. Both in `simdash.json` → `"drift"`.
- **Ideal countersteer** = the front wheels pointing where the car is going, i.e. a steering angle equal to the drift angle: `angle ÷ steering lock` of the wheel. Within ±8 % of the wheel counts as right.
- **Spin**: the part of the yaw rate that does not come from following the curve is exactly how fast the drift angle grows. Once in the good zone (or past it), if the angle keeps growing faster than **45°/s** for 150 ms with the wheel already at the ideal countersteer (or at full lock) and yaw above 30°/s, more countersteer will not catch it. It also warns when the angle grows faster than 140°/s whatever you do, or passes 100°.
- **Grip snap**: still sideways (≥ 10°), a rear tyre that was sliding (Forza combined slip ≥ 1) grips again (≤ 0.45) within 350 ms. Without per-wheel slip (older AC), the angle collapsing faster than 120°/s counts instead.
- A drift starts at 10°, ends after 350 ms under 6° (or under the speed threshold), and counts if it lasted half a second and reached 15°.

```jsonc
"drift": { "activo": true, "velocidadMinKmh": 20, "suavizadoMs": 80 }
```

- `"activo"`: `false` = the PC does not work out or send the Drift data at all.
- `"velocidadMinKmh"`: under this speed the angle is 0.
- `"suavizadoMs"`: smoothing of the angle (0 = none). More = steadier but later.

**Assetto Corsa**: the screen works with the same data (`localVelocity`, `localAngularVel`, `steerAngle` and, in AC versions that publish it, each tyre's `slipAngle`, shown as 1 = 8°). Not checked yet against a real AC session: if the countersteer or the angle reads backwards in AC, report it (car, AC/CSP version and which way it reads).

### Buttons

Big buttons with haptic feedback. They light up with the car's real state (lights, high beams, indicators, hazards, wipers, limiter…). The ones marked "hold" (horn, flash, look back) stay pressed while your finger is on them. If you start a swipe on a button, it changes screen without pressing it.

At the top of the button screen you still see gear and speed.

#### Button layouts

*Settings → Button layout* picks how the buttons are laid out. Each phone keeps its own: a paired phone saves it on the PC (in `simdash-datos/dispositivos.json`, like its screens), an unpaired one in its browser.

- **Classic**: the uniform grid of earlier versions, in the order of `simdash.json`. The default.
- **Wheel**: made for a glance while driving. The buttons are split into **groups**, each in its own zone with its own colour (border, title and the bar on top of each button). One zone is always on screen: with Forza the **menu**, with a real **D-pad** (Enter in the middle) and a big **Esc** beside it; with AC the **car** buttons (lights, indicators, horn, wipers…). Beside it, the car buttons with **tabs** for the other groups (view, aids, more, custom, recording): one tap on a tab and its buttons take the zone. The tab you chose is remembered. The buttons you press most (horn, indicators, hazards, rewind, handbrake, Esc) are **double size**.
- **Left-hand**: Wheel mirrored, with the fixed zone on the other side.
- **Compact**: every group at once, each in its zone, smaller buttons. Nothing to switch.

All of them fit the screen without scrolling. The Wheel, Left-hand and Compact layouts also work **upright** (phone standing next to the wheel): the button screen (and [Drift](#drift)) follows the phone's rotation, while the other screens still ask you to turn it sideways. Classic stays landscape as before (and, in full screen or installed as an app, it locks the phone in landscape, Drift included).

For the wheel: icons wherever possible, white on near-black, a margin round the edges so a finger resting on the phone's edge presses nothing, vibration when pressing and a short flash when the tap is sent. Without pairing the buttons are shown dimmed and do nothing, as always.

| Wheel (Forza) | Wheel (AC) |
|---|---|
| ![Wheel, Forza](docs/capturas/botonera/forza-volante-h.png) | ![Wheel, AC](docs/capturas/botonera/ac-volante-h.png) |
| **Compact (Forza)** | **Left-hand (AC)** |
| ![Compact, Forza](docs/capturas/botonera/forza-compacto-h.png) | ![Left-hand, AC](docs/capturas/botonera/ac-zurdo-h.png) |

| Wheel, upright (Forza) | Left-hand, upright (Forza) | Compact, upright (AC) |
|---|---|---|
| ![Wheel upright](docs/capturas/botonera/forza-volante-v.png) | ![Left-hand upright](docs/capturas/botonera/forza-zurdo-v.png) | ![Compact upright](docs/capturas/botonera/ac-compacto-v.png) |

The other screenshots (every layout, AC and Forza, landscape and upright) are in [docs/capturas/botonera](docs/capturas/botonera). Which group and size each button has is set in `simdash.json` (`"grupo"` and `"tamano"`, see [The keys](#the-keys-simdashjson)).

### Music

Whatever is playing on the PC: **Spotify**, YouTube or Spotify web in Chrome/Edge, the Windows media player, Apple Music, Deezer… Any app that shows up in Windows' media controls (the panel that appears when you change the volume, or in the taskbar). simdash reads it with the same Windows API (`GlobalSystemMediaTransportControlsSessionManager`).

- **Cover art** (also as a blurred background), title, artist, album and which app it comes from.
- **Progress bar** with the time.
- Big **previous, play/pause, next**.
- **Volume −, mute, volume +**: the Windows master volume (media keys), so you never have to leave the game.

If several things are playing, the one Windows considers "current" wins (the last one that started). If no app is registered, play/next/previous are sent as plain media keys.

### Mirror

A **live area of the PC screen on the phone**, meant for AC's virtual mirror (F11, top centre), though it works for anything on screen: CSP's real mirrors in the cockpit view, the car's display, another app…

1. In game, turn on the **virtual mirror** (F11 or the "Virtual mirror" button on the button screen).
2. On the phone, go to the **Mirror** screen (the last one) and tap **Adjust area**: you will see the whole PC screen.
3. **Drag your finger** over the mirror to mark it and tap **Save area**. It is saved in `simdash.json` → `"retrovisor"` → `"zona"` (as fractions of the screen, so it does not depend on the resolution).

How it works: simdash captures the screen with **Windows Graphics Capture** (the Windows API OBS uses), the GPU crops just the area, it is encoded as **JPEG** and sent to the phone over its own WebSocket, always the latest frame (if the Wi-Fi stalls, frames are dropped instead of building up lag). **It only captures while the Mirror screen is open** on the phone; the rest of the time it costs nothing.

It only captures **with a game open** (simdash is receiving the game's telemetry): with no game the phone says so and nothing is captured, and closing the game stops it. Only [paired](#pairing-and-security) phones can see it.

Options in `simdash.json` → `"retrovisor"`: `"fps"` (30), JPEG `"calidad"` (70), `"anchoMax"` (960 px; wider areas are scaled down) and `"monitor"` (-1 = the monitor AC is on; 0, 1… to pick another).

Good to know:

- Needs **Windows 10 2004** or later. On **Windows 10**, Windows draws a **yellow border** around the screen while capturing (Windows enforces it); on **Windows 11** simdash asks for it to be removed.
- If the image is **black**, run AC in **borderless window** instead of exclusive full screen (the console warns you).
- **Latency**: not measured yet without Windows. Given how it works (capture + a few ms of JPEG + Wi-Fi) it should be around 50–150 ms; 5 GHz Wi-Fi helps. If it stutters, lower `"fps"` to 20 or `"anchoMax"` to 640.
- **WebRTC** was ruled out: with a small area almost all the latency is the Wi-Fi, and WebRTC would need a video encoder and a negotiation that make the exe much more complex for little gain. If JPEG falls short, it is the next step.

### OBS

The last screen: a big **OBS clip**, **Record/Stop** with the time, **Replay buffer** and **Mic**, and OBS's **scenes** to switch with one tap. Everything in [OBS](#obs).

### Parking camera (research, not implemented)

- AC and CSP **do not expose any camera image** to external programs. The virtual mirror (F11) is in practice already a rear camera, and that is what the Mirror screen uses.
- **CSP can build one**: from Lua, `ac.GeometryShot` renders the scene from any camera (position, direction, field of view) to a texture (that is how some CSP cars with a screen do their reversing camera), and `:accessData()` brings the pixels to the CPU. A CSP app could place a camera on the rear bumper and pass the image to simdash through shared memory, as it already does for the lights.
- **The cost**: an extra render of the whole scene every frame (an FPS drop you notice in No Hesi traffic), copying the image from GPU to CPU in Lua, and it is unclear whether servers allow it online. That is why it is not done. An option that already works: if your car has a CSP screen with a rear camera visible in the cockpit view, point the mirror area at it.

### Settings (⚙)

**Language** (English, Español, Deutsch, Français), pressure in bar or psi, vibration, keep screen on, the theme (and a button to change it), the [button layout](#button-layouts), the [Drift](#drift) good zone and steering lock, whether this phone is paired, which **screens** it shows (see [Pairing and security](#pairing-and-security)), CSP app status and how to install the web page as an app.

![Settings in Spanish](docs/capturas/idiomas/es-ajustes.png)

### Languages

The phone app speaks **English, Español, Deutsch and Français**. On first run it uses the phone's language if it is one of those four, otherwise English. Change it in *Settings → Language*; the choice is saved on that phone. The texts live in [src/SimDash/web/lang](src/SimDash/web/lang) (`en.json`, `es.json`, `de.json`, `fr.json`, all with the same keys); any text missing in a language falls back to English. The PC console is still in Spanish.

| Español (settings) | Deutsch (drive) | Français (buttons) |
|---|---|---|
| ![ES](docs/capturas/idiomas/es-ajustes.png) | ![DE](docs/capturas/idiomas/de-conduccion.png) | ![FR](docs/capturas/idiomas/fr-botonera.png) |

Button names come from `simdash.json` (each action's `"nombre"`). If it is the default one, the phone translates it by the action id (`luces`, `warning`…): simdash sends `"builtin": true` when the name has not been changed. If you changed it, it is shown exactly as you wrote it, in every language. PC messages (no music, key not assigned…) and the theme's "why" carry a code the phone translates; the Spanish text is still sent alongside for anyone reading it by hand. The keys and fields of `simdash.json` do not change.

## Car and brand themes

The dash dresses itself for the car you drive: brand colours, a dial or bar tach like its real cluster, the number font, and the colour, shape and flashing of the shift lights. It switches **by itself, live,** when you change car, with no reload.

| Civic Type R | BMW M | Audi RS |
|---|---|---|
| ![Civic Type R](docs/capturas/temas/1-civic-type-r.png) | ![BMW M](docs/capturas/temas/2-bmw-m.png) | ![Audi RS](docs/capturas/temas/3-audi-rs.png) |
| **Lancer Evolution** | **Supra MKIV** | **Default** |
| ![Lancer Evo](docs/capturas/temas/4-lancer-evo.png) | ![Supra MKIV](docs/capturas/temas/5-supra-mkiv.png) | ![Default](docs/capturas/temas/6-defecto.png) |

The other brands are in [docs/capturas/temas/marcas](docs/capturas/temas/marcas).

### How it is chosen

From most to least important:

1. **Picked by hand** on the phone: lasts until you change car.
2. **Pinned to this car** from the phone (saved on the PC, see below).
3. **Car theme**: Civic Type R, BMW M, Audi RS, Lancer Evolution, Supra MKIV.
4. **Brand theme**.
5. **Default** (the original cyan and blue).

The **brand** comes from:

- The `"brand"` (and `"name"`) in `content\cars\<car>\ui\ui_car.json`, which simdash reads on the gaming PC. It looks for the AC folder in `"carpetaAC"` in `simdash.json`, in Steam or, if AC is running, wherever its `acs.exe` is. Many mod `ui_car.json` files are not valid JSON (line breaks in the description, extra commas): no problem, the brand and name are extracted anyway. If `ui_car.json` names a tuner (Pandem, Rocket Bunny…) that is not a brand with a theme, the id is used.
- Otherwise, from the **car id**, even for mods without the brand in the name: each brand alias found in the id scores 3 and each model that gives it away scores 2 (`supra`, `ae86`, `chaser`, `e46`, `m3`, `evo9`, `lancer`, `r34`, `s15`, `rx7`, `22b`, `911`, `huracan`…). So `srp_supra_jza80_rz` is a Supra MKIV, `wdts_lancer_evo9_mr` an Evo and `ks_mercedes_190_evo2` a Mercedes even though it says "evo". Each brand's models are listed in its theme (`"modelos"`).

The name shown at the top of the phone is the one from `ui_car.json` if there is one.

### From the phone

Tap the **theme** button (the bars) in the top bar (or *Settings → Theme → Change*):

![Theme picker](docs/capturas/temas/7-selector.png)

- At the top: which theme is active and **why** ("By car: Supra MKIV, brand Toyota from ui_car.json", "By brand…", "Default: brand not recognised for…"), and where the shift-light RPM comes from.
- Tap any theme to **set it by hand** (until you change car). **Back to automatic** undoes it.
- **Pin … to this car**: saved in `simdash.json` and always used with that car:

  ```json
  "temas": { "porCoche": { "ks_toyota_supra_mkiv": "ferrari" } }
  ```

  **Unpin** removes it. You can also edit it by hand (with simdash closed).

### Shift lights per car

Max RPM is the car's own: the **real limiter** read by the CSP app; if that is missing, the **maxRpm** AC gives in its shared memory; and only if AC gives nothing, the highest seen. simdash never makes up a number; the theme picker shows which one is in use. The theme decides colours, shape (pill, dot, hexagon, segment, bar) and whether they light from left to right or from the sides towards the centre. Where they start and where they tell you to shift is still `"lucesCambio"` in `simdash.json` (as a fraction of that max RPM).

### Included themes

| Theme | Type | Tach | Style |
|---|---|---|---|
| simdash | default | bar | Race dash: graphite, thin lines, angled cuts and safety orange; wedge rev bar and green-yellow-red lights with a blue flash. |
| Honda | brand | bar | S2000 digital cluster: amber segment bar, LCD numbers, Honda red. |
| **Civic Type R** | car (Honda) | bar | +R mode: Championship white on black, Type R red, green-yellow-red LEDs on top and a red flash. Civics with "type r", "ctr", EK9, EP3, FD2, FN2, FK2, FK8, FL5. |
| BMW | brand | dial | Classic night cluster: orange lighting, white needles, black dials. |
| **BMW M** | car (BMW) | bar | M mode: the three M stripes (light blue, dark blue, red), italics, tricolour M lights with a red flash. M1–M8, 1M, CS, CSL. |
| Audi | brand | dial | Virtual cockpit: graphite, white, Audi red accents, wide type. |
| **Audi RS** | car (Audi) | bar | RS display: Nardo grey, honeycomb, flashing green-yellow-red shift bar. RS2–RS7, RS Q8, TT RS, R8. |
| Mitsubishi | brand | dial | Ralliart: black, silver and red, rally type. |
| **Lancer Evolution** | car (Mitsubishi) | dial | Rally: Ralliart red slash, auxiliary-lamp yellow, sticker stripe. Lancer, Evo IV–X, TME. |
| Toyota | brand | bar | Toyota GR: black, white and GR red, GR Yaris rally bar ("GR" badge). |
| **Supra MKIV** | car (Toyota) | dial | 90s JDM at night: analogue dial with orange light, old-screen scanlines. Supras with MKIV/MK4/A80/JZA80/RZ/2JZ. |
| Nissan | brand | dial | Nismo: black, white and red, GT-R style data screen, lights closing in towards the centre. |
| Mazda | brand | dial | Clean central tach, machine grey and Soul Red Crystal. |
| Subaru | brand | dial | WRX STI: WR blue, gold, STI cherry red, segment lights. |
| Porsche | brand | dial | White-on-black central tach, Guards red; lights on both sides rising in yellow and flashing blue (GT3 Track screen). |
| Ferrari | brand | dial | Modena yellow on Rosso Corsa, green-red-blue F1 steering-wheel lights. |
| Mercedes-AMG | brand | bar | Supersport: silver and black, petrol green, lights closing in towards the centre. |
| Ford | brand | bar | Ford Performance: blue with two white stripes, Mustang Track mode bar. |
| Lamborghini | brand | bar | Corsa mode: giallo on black, very sharp cuts, hexagonal lights that warn in green. |

No theme uses logos: at most the name as text (the badge at the top: "TYPE R", "M", "RS", "EVO", "SUPRA"…). The fonts are free (SIL OFL) and bundled in the exe. The theme JSON format is unchanged; the newer fields (`reloj`, `luces.parpadeoMs`, `luces.porZonas`) are optional.

### Adding or changing a theme

Each theme is a JSON file. Your own needs **no rebuild**: create a `simdash-temas` folder next to `simdash.exe` and drop the `.json` there; with the same `"id"` as a built-in one, it replaces it. The easiest way is to copy one from [src/SimDash/temas](src/SimDash/temas) and edit it. On start, the console tells you if any is broken and why.

```json
{
  "id": "nissan_gtr_r34",
  "nombre": "Skyline GT-R R34",
  "tipo": "coche",
  "marca": "nissan",
  "descripcion": "Shown in the theme picker.",
  "insignia": "GT-R",
  "coincide": [["skyline", "bnr34"], ["r34", "bnr34"]],
  "luces": { "zonas": [{ "color": "#7fb2ff", "n": 8 }, { "color": "#c3002f", "n": 4 }], "cambio": "#ffffff", "forma": "punto", "orden": "izquierda" },
  "variables": { "--accent": "#2f7bff", "--gear": "#e9f1ff", "--num": "\"Exo 2\", sans-serif" }
}
```

- `"tipo"`: `"marca"` (brand), `"coche"` (car) or `"defecto"` (default, built-in only).
- **Brand**: `"marca"` (a short id: `"nissan"`), `"alias"` (how the brand appears in ids, in the `brand` of ui_car.json or in the name) and `"modelos"` (words that give the brand away even when it is not named). A trailing `*` means "starts with" (`"honda*"` matches `hondafk8`); several words must be consecutive (`"type r"` matches `type_r` and `Type R`).
- **Car**: `"marca"` (its brand) and `"coincide"`: groups of words searched in the id and in the ui_car.json name; **every group** must match, and within a group **any** word will do. The example: "skyline or bnr34" **and** "r34 or bnr34".
- `"luces"`: colour `"zonas"` from outside in (30 lights at most), `"cambio"` (the "shift!" flash colour), `"forma"` (`pastilla` pill, `punto` dot, `hexagono` hexagon, `segmento` segment, `barra` bar) and `"orden"` (`izquierda` left-to-right or `centro`; with `centro` the zones are half a strip, mirrored). Optional: `"parpadeoMs"` (shift flash interval, 0 to 1000; 0 = steady, no flashing; default 70) and `"porZonas"` (`true` = each zone lights up all at once, like some steering-wheel lights).
- `"reloj"` (optional): `"esfera"` (round tach dial) or `"barra"` (wedge rev bar with a big gear next to it). Without it, a dial. Older themes without these fields are read as before.
- `"variables"`: CSS variables of the web page; anything you leave out stays as in the default theme. The available ones (with their defaults) are at the top of [src/SimDash/web/app.css](src/SimDash/web/app.css): background (`--app-bg`, `--bg`, `--stripe`, `--stripe-h`), panels (`--panel`, `--panel-pattern`, `--panel-radius`, `--line`), cut corners (`--cut` the size, `--cut-a` and `--cut-b` the line colour of the top-left and bottom-right cuts), UI font (`--ui`), "shift!" colour (`--led-shift`), text (`--text`, `--dim`), accents (`--accent`, `--accent2`, `--hot`), gauge (`--rpm1..3`, `--arc-width`, `--arc-cap`, `--redline`, `--tick…`, `--gauge-face`), gear (`--gear`, `--gear-glow`, `--gear-font`, `--gear-style`, `--gear-skew`), numbers (`--num`, `--num-weight`, `--num-scale`), unlit lights (`--led-off`), buttons (`--btn-…`) and badge (`--badge-…`). Bundled fonts: Sofia Sans Extra Condensed (the default number font), Barlow Condensed (the UI font), Teko, JetBrains Mono, Orbitron, Rajdhani, Saira Condensed, Michroma, Chakra Petch, Titillium Web, Exo 2 (regular and italic), Oswald, Oxanium and Russo One.

Warning colours (telltales, tyre temperature, delta) do not change with the theme: green is good, amber is caution and red is danger in all of them.

## OBS

simdash talks to **OBS Studio** (28 or newer) through **obs-websocket** 5, the server built into OBS. From the phone:

- **OBS clip**: saves the last seconds as a video (OBS's *replay buffer*). When it is saved, the phone vibrates twice and shows the file name. If the replay buffer is off, a big **Turn on replay buffer** button appears.
- **Record / Stop**, with the time, also in the top bar (red **● 2:47**) on every screen. **RPL** in green = replay buffer on. Tap either to go to the OBS screen.
- **Replay buffer** on/off.
- **Scenes**: OBS's list in its order; the current one is lit.
- **Mic**: mute/unmute the OBS mic (the one in *Settings → Audio → Mic/Aux*; otherwise the first audio input capture; or the one set in `"micro"`).

The button screen also gets **OBS clip** and **OBS record** at the end.

**CSP clip is not OBS clip**: *CSP clip* (button screen, `Ctrl+Shift+S`) saves an **AC replay** (the one you watch with the game's replay camera); *OBS clip* saves a **video** of whatever OBS captures.

If OBS is closed nothing breaks: the rest of simdash keeps working and it connects by itself when you open OBS (also after closing and reopening it). The console says so: "OBS conectado (OBS 31.0.2)", "● OBS grabando", "Clip de OBS guardado: Replay … .mkv", "OBS: contraseña incorrecta…".

### In OBS (once)

1. **WebSocket server**: *Tools → WebSocket Server Settings*:
   - Tick **Enable WebSocket server**.
   - **Server Port**: `4455` (the default).
   - Keep **Enable Authentication** ticked. Click **Show Connect Info** and copy the **password**.
2. **Replay buffer** (for OBS clip): *Settings → Output*.
   - **Simple** output mode: under *Recording*, **Recording Quality** can't be "Same as stream" (OBS doesn't allow the replay buffer with it); pick e.g. "High Quality, Medium File Size". Below, tick **Enable Replay Buffer** and set **Maximum Replay Time** (the seconds each clip keeps; 30–60 is good for No Hesi).
   - **Advanced** mode: *Replay Buffer* tab, tick **Enable Replay Buffer** and set the maximum time.
   - Clips go to the **recording path** of *Settings → Output*, as `Replay 2026-12-12 21-03-11.mkv`.
3. The replay buffer has to be **started** each time you open OBS (OBS's *Start Replay Buffer* button, or **Replay buffer** on the phone). While it is on it keeps the last seconds in memory; it only writes a file when you tap **OBS clip**.

### In `simdash.json`

```json
"obs": { "activo": true, "host": "127.0.0.1", "puerto": 4455, "password": "the-OBS-one", "micro": "" }
```

- `"password"`: the one from *Show Connect Info*. Empty if you turned authentication off in OBS.
- `"host"` and `"puerto"`: OBS on this same PC (`127.0.0.1`), port 4455. If OBS runs on another PC, its IP (and allow the port in that PC's firewall).
- `"micro"`: the exact name of the audio input the **Mic** button mutes (as shown in OBS's mixer). Empty = automatic.
- `"activo": false`: simdash doesn't try to connect, the OBS screen says "OBS turned off" and the button screen has no OBS buttons.

An older `simdash.json` has no `"obs"`: add it by hand (with simdash closed), otherwise the defaults above are used **without a password** and the phone says "OBS asks for a password".

## The keys: `simdash.json`

Each button is an action with a key combination. simdash presses them with `SendInput` using **scancodes** (like a real keyboard: both DirectInput and the rest of Windows see them), respecting your keyboard layout.

The defaults are the **stock AC and CSP keys**. Actions without a stock key use **F13, F14, F15…**: keys Windows knows about but no normal keyboard has, so they never clash with anything. You only need to bind them once in Content Manager (next section). This is the AC list (`"acciones"`); Forza has its own, `"accionesForza"`: see [Forza buttons](#forza-buttons).

| Button | Action (`id`) | Key | Source |
|---|---|---|---|
| Lights | `luces` | `L` | AC · Headlights |
| High beams | `largas` | `Alt+L` | CSP · High/low beams |
| Flash (hold) | `rafagas` | `F13` | AC · Flash headlights → **bind in CM** |
| Left indicator | `intermitente_izq` | `Alt+Left` | CSP · Left turn signal |
| Hazards | `warning` | `Alt+Down` | CSP · Hazards |
| Right indicator | `intermitente_der` | `Alt+Right` | CSP · Right turn signal |
| Horn (hold) | `claxon` | `H` | AC · Horn |
| Wipers + / − / off | `limpias_mas`, `limpias_menos`, `limpias_off` | `Alt+NumPad2`, `Alt+NumPad1`, `Alt+NumPad0` | CSP · Wipers |
| Pit limiter | `limitador` | `F14` | CSP · Pit limiter → **bind in CM** |
| Fog lights (extra A) | `extra_a` | `Alt+NumPad7` | CSP · Extra option A (depends on the car: fog lights, extra light…) |
| Camera | `camara` | `F1` | AC · Change camera |
| Virtual mirror | `retrovisor` | `F11` | AC · Virtual mirror |
| Look back (hold) | `mirar_atras` | `F15` | AC · Glance back → **bind in CM** |
| TC + / TC − | `tc_mas`, `tc_menos` | `Ctrl+T`, `Ctrl+Shift+T` | AC |
| ABS + / ABS − | `abs_mas`, `abs_menos` | `Ctrl+A`, `Ctrl+Shift+A` | AC |
| CSP clip | `guardar_clip` | `Ctrl+Shift+S` | CSP · Saves an AC replay of the last 30 s (the OBS video is **OBS clip**) |

Each action in `simdash.json` looks like this:

```json
{ "id": "rafagas", "nombre": "Ráfagas", "teclas": "F13", "modo": "mantener", "nota": "AC · Flash headlights: asígnale F13 en Content Manager" }
```

- `teclas`: written the way CSP writes them. Modifiers `Ctrl`, `Shift`, `Alt` joined with `+`. Keys: letters, `D0`–`D9` (number row), `F1`–`F24`, `Left` `Right` `Up` `Down`, `NumPad0`–`NumPad9`, `Add` `Subtract` `Multiply` `Divide`, `Home` `End` `PageUp` `PageDown` `Insert` `Delete`, `Space` `Enter` `Tab` `Escape`, `Oemtilde` and the other `Oem…`. Empty = no key (the phone warns you).
- `modo`: `"pulsar"` (one tap) or `"mantener"` (held while your finger is down).
- `visible`: `false` hides the button without deleting the action.
- `grupo`: the zone the button goes to in the Wheel, Left-hand and Compact layouts: `"coche"` (car), `"menu"`, `"vista"` (view), `"ayudas"` (aids), `"extra"` (more), `"personalizado"` (custom), `"obs"` (recording) or a **name of your own**, which becomes its own zone with that title. Stock: lights, indicators, horn, wipers and limiter in `"coche"`; camera, mirror and look back in `"vista"`; TC and ABS in `"ayudas"`; CSP clip in `"obs"`. In Forza: Esc, Enter, Space, the arrows, options 1–4 and map in `"menu"`; horn, rewind, handbrake, ping and roof in `"coche"`; ANNA, Forza Link, telemetry, leaderboard and radio in `"extra"`. A `simdash.json` from before the groups is not rewritten: an action without `"grupo"` takes the stock one of its `id` (`"personalizado"` for one you added).
- `tamano`: `"grande"` (double size in the wheel layouts) or `"normal"`. Leave it out for the stock size (big: horn, indicators, hazards, rewind, handbrake and Esc).
- `boton`: virtual gamepad button (see below).
- You can **add actions**: copy one and change its `id` and key (e.g. `"extra_b"` with `"Alt+NumPad8"` for CSP's Extra option B). The order of the list is the order of the button screen.

Other options: `"obs"` (see [OBS](#obs)), `"puerto"` (8080), `"https"` and `"puertoHttps"` (8443), `"frecuenciaHz"` (updates per second to the phone, 30), `"pulsacionMs"` (how long a key is held on a tap, 70 ms: AC reads the keyboard once per frame and shorter presses can be missed), `"mantenerMaxMs"` (safety: a "stuck" horn is released after 8 s), `"instalarAppCsp"` and `"carpetaAC"`.

Security options: `"emparejamiento"` (true; see [Pairing and security](#pairing-and-security)) and `"hostsPermitidos"` (extra names you open simdash under).

After editing `simdash.json`, close and reopen simdash. If something is mistyped, the console tells you what and on which line.

Things simdash already handles: numpad keys work even with **Num Lock** off, and `Oem…` keys are pressed on the right physical key even with a non-US keyboard layout.

## What to bind in Content Manager

Only needed for actions without a stock key (and for any you have changed). In Content Manager → **Settings → Assetto Corsa → Controls**:

| Phone button | Where in Content Manager | What to bind |
|---|---|---|
| Flash | AC controls, car buttons: *Flash headlights* | `F13` |
| Pit limiter | **Custom Shaders Patch** section (the patch's extra buttons): *Pit limiter* | `F14` |
| Look back | AC controls, view: *Glance back* | `F15` |

**The trick to bind F13–F15:** with **simdash running**, click the key slot in Content Manager (it waits for a key) and **tap the button on the phone**. simdash presses F13 in the active window, which is Content Manager, and it is bound. Do the same for F14 and F15.

While you are there, check you have not changed the stock ones (lights `L`, horn `H`, indicators `Alt+←/→`, hazards `Alt+↓`, high beams `Alt+L`, wipers `Alt+Num0/1/2`). If you use other keys or wheel buttons, put the keyboard keys you use in `simdash.json`.

> If Content Manager does not accept F13 when pressed, you can set it by hand in `Documents\Assetto Corsa\cfg\controls.ini`, in the action's section: `KEY=0x7C` (F13), `0x7D` (F14), `0x7E` (F15).

### Virtual gamepad (optional)

Instead of keys, simdash can press buttons on a **virtual Xbox controller** (useful if an action can only be bound to a gamepad, or if you want it to work even when AC is not focused). It needs the **ViGEmBus** driver installed (github.com/nefarius/ViGEmBus/releases). Then:

```json
"mandoVirtual": { "activo": true },
"acciones": [ { "id": "rafagas", "nombre": "Ráfagas", "teclas": "F13", "modo": "mantener", "boton": "RB" }, … ]
```

Buttons: `A B X Y LB RB Back Start LS RS Arriba Abajo Izquierda Derecha`. Actions with `boton` use the gamepad; the rest use keys. In Content Manager you bind them as before: click the slot and tap the button on the phone.

## Pairing and security

Anyone on your Wi-Fi can open simdash's address, so the buttons are locked to **paired phones**. Pairing takes a few seconds and is done once per phone:

1. On a new phone the page works **view only**: drive screen, music and OBS state, nothing that acts on the PC. The button screen says so, with a **Pair** button (tapping any button opens it too).
2. Tap **Pair**. The PC shows a **6-digit code** in the simdash console (and on `http://localhost:8080/qr`, only when opened on the PC itself).
3. Type it on the phone. Done: the phone keeps a long random key (in the browser's storage) and sends it every time it connects.

Without pairing, the PC rejects button presses, music, OBS, theme changes and the mirror **on its side**, not just by hiding buttons. The browser on the PC itself (`localhost`) does not need pairing.

How it is protected:

- The code is **single use**, expires after **2 minutes** and is burnt after **5 wrong tries**. After **15 wrong codes** in 15 minutes, pairing is locked for 15 minutes. Asking for a code again reuses the current one, so it does not give extra tries.
- The PC only stores a **hash** of each phone's key, in `simdash-datos\dispositivos.json`. They survive restarts.
- **Origin and Host checks**: the WebSocket and the API only answer simdash's own page, and only when the PC is called by its IP, its name (also `name.local`) or `localhost`. That stops another website in your browser from pressing keys, including the "DNS rebinding" trick. If you open simdash under some other name of your own (a hosts file entry, your router's DNS), add it to `"hostsPermitidos"`: `"hostsPermitidos": ["simdash.home"]`.

**Seeing and forgetting phones**: `simdash --dispositivos` lists them (id, name such as "Android · Chrome", when it was paired and last seen). `simdash --olvidar <id>` forgets one, `simdash --olvidar todos` forgets all of them. It works with simdash open: the change applies at once and that phone goes back to view only. The `/qr` page opened on the PC lists them too, with a **Forget** button.

**Screens per phone**: once paired, each phone can turn off screens it does not use in *Settings → Screens* (Drive, Drift, Buttons, Music, Mirror, OBS). It is saved on the PC for that phone. A screen that is off is not just hidden: the PC stops sending its data to that phone and refuses its commands (with the mirror off, not a single frame is sent).

**Turning pairing off** (any device on the network can use everything, as in older versions): `"emparejamiento": false` in `simdash.json`. Not recommended.

Updating from an older version: phones you already used just have to pair once.

## Installing it as a real app

Chrome only lets you **install** a web page (full screen, no browser bar, landscape, and keeping the screen on with the official API) over **HTTPS**. At home there is no domain, so there are three ways:

1. **The easy way (HTTP):** *Add to Home screen* from `http://…:8080`. This creates a shortcut; when you open it and tap the screen it goes full screen and landscape, and simdash uses a trick to keep the screen on. Everything works, but Chrome's bar may show until you tap.
2. **The full way (HTTPS with simdash's certificate, recommended):** simdash creates its own certificate for your PC.
   1. On the phone open `http://PC-IP:8080/certificado` (or Settings ⚙ → certificate link). It downloads `simdash-ca.crt`.
   2. Android: *Settings → Security & privacy → More security settings → Encryption & credentials → Install a certificate → **CA certificate*** → pick `simdash-ca.crt`. (The exact menu names vary by brand; search Settings for "certificate".) Android warns that a CA can see your traffic: this certificate only works for the simdash on your PC and its key never leaves `simdash-datos\`.
   3. Open `https://PC-IP:8443/` (the console shows it) → ⋮ menu → **Install app / Add to Home screen**.
3. **Without a certificate:** in Chrome on the phone open `chrome://flags/#unsafely-treat-insecure-origin-as-secure`, enable it, enter `http://PC-IP:8080` and restart Chrome. Then install from `http://…:8080` as in step 2.3.

To keep the PC's IP from changing, fix it in the router (DHCP reservation). If it changes, the certificate is regenerated when simdash starts (the CA installed on the phone stays valid).

## Anticheat and No Hesi

simdash does the same things as tools used every day on public servers:

- **It reads AC's official shared memory** (`acpmf_physics`, `acpmf_graphics`, `acpmf_static`) read-only, like SimHub or CrewChief. It does not inject into AC, does not write to its memory and does not touch game files (except copying the CSP app to `apps\lua`; for themes it only **reads** the car's `ui_car.json`, like Content Manager).
- **It presses keys** with `SendInput`, like a keyboard, a Stream Deck or a macro program.
- **The mirror captures the screen** with Windows Graphics Capture, like OBS or the Snipping Tool: it only sees the image already on the monitor.
- **The SimDash CSP app** only reads your own car's state (`ac.getCar(0)`) and writes it to a shared memory with the `AcTools.CSP.Limited.` prefix, the one CSP allows any script to use. It does not change controls, physics or anything in the game.

I do not know of any server setting that blocks CSP Lua apps; if a server did, you would only lose the light telltales.

## What AC/CSP do not allow (or not fully)

- **Light, indicator and wiper telltales**: AC does not provide them; only with the CSP app.
- **Delta**: classic AC does not provide it (ACC does). simdash computes it and needs a full reference lap; No Hesi has no laps.
- **TC/ABS level**: AC only says whether they are on; the level and whether they are working right now come from the CSP app.
- **No Hesi score**, traffic, etc.: not in any public shared memory.
- **Keys go to the active window**: AC has to be in the foreground. If you run AC/Content Manager **as administrator**, Windows does not let a normal program send it keys: run simdash as administrator too (the console warns you if this happens).
- **Flash/pit limiter/look back** have no stock key: they need binding once (see above).

## Log

simdash writes a small log next to the exe: `simdash-datos/simdash.log`. It has the events that help to find a problem, never the telemetry of each frame:

- start: version, Windows, a summary of `simdash.json` (the OBS password is never written, only whether there is one), the ports it listens on;
- phones connecting and disconnecting, the game found or lost (AC, Forza), the first Forza packet, Forza's `IsRaceOn` changes, packets that are not Data Out (counted, a few lines at most);
- **every button press**: the action, the list (AC or Forza), the key and the result (sent, no key, unknown, or the Windows error), plus the window that got the key;
- OBS connected or failing, warnings and errors (with the stack trace of unexpected errors).

Each line has date, time and level: `2026-05-20 21:04:13.120 INFO  Botón «mapa» [Forza] toque: M (posición US).` The messages are the same as in the console, in Spanish. Personal data is removed before writing: your Windows user name in paths becomes `<usuario>`, network IPs keep only their last number (`x.x.x.37`), and anything that looks like `password=…` or `token=…` becomes `***`. If you open an issue, you can attach it.

It writes into a memory buffer that goes to disk every second (warnings and errors at once). At 2 MB it is renamed `simdash.1.log` and a new one starts; two old ones are kept. In `simdash.json`:

```json
"log": { "activo": true, "nivel": "info", "maxMB": 2, "antiguos": 2 }
```

- `"activo"`: `false` writes nothing.
- `"nivel"`: `"error"`, `"aviso"` (warnings and errors), `"info"` (default) or `"detalle"` (more detail, for when you are chasing a problem).
- `"maxMB"`, `"antiguos"`: size before rotating and how many old logs are kept.

## Troubleshooting

- **The phone does not load the page**: same Wi-Fi as the PC (not the guest network: many routers isolate guests), PC network set to *private*, firewall rule (`simdash --firewall`). Try the PC's browser first with `http://localhost:8080`.
- **The page loads but says "Waiting for the game" (or "Waiting for Assetto Corsa" with `"juego": "ac"`)**: no session running yet. It connects by itself when you get on track.
- **Forza: the page stays on "Waiting for the game"**: Data Out off, or a different IP/port in the game than in `simdash.json` (`127.0.0.1`, `5301`); Forza only sends while you drive. If the console never says `Forza: llega Data Out…` and you have the Microsoft Store version, see the loopback exemption in [Forza Horizon](#firewall-and-microsoft-store-version). If it says `no puedo escuchar en …`, another program uses that port: change it in both places.
- **The buttons vibrate but nothing happens in game**: AC is not in the foreground; or that action's key in CM is not the one in `simdash.json`; or AC runs as administrator and simdash does not.
- **What did a button do?** Look in `simdash-datos/simdash.log` ([Log](#log)): each press has a line with the action and its key, and another with the window that got it (`⌨  M → ForzaHorizon6`). If that window is not the game, the game did not have focus.
- **A button warns "no key"**: that action has `"teclas": ""` in `simdash.json`.
- **Light telltales are off**: the CSP app is missing or not loading (check its window in game).
- **The phone screen turns off**: tap the screen once after opening it (Chrome needs a tap to enable "keep screen on"); HTTPS works better.
- **The OBS screen says "OBS isn't open"** with OBS open: *Enable WebSocket server* is off in OBS (*Tools → WebSocket Server Settings*) or the port isn't the one in `simdash.json`.
- **"OBS asks for a password" / "Wrong password"**: copy the one from *Show Connect Info* into `simdash.json` → `"obs"` → `"password"` and restart simdash.
- **OBS clip says the replay buffer isn't enabled**: enable it in *Settings → Output* (see [In OBS](#in-obs-once)); in Simple mode, change the recording quality from "Same as stream".
- **The mirror is black or frozen**: AC in "borderless window"; check that the virtual mirror is on (F11) and that the saved area covers it (Adjust area).
- **The theme is not my car's**: on the phone, the theme picker says why it chose it. If it says "guessed from the id" and the console warned it cannot find the Assetto Corsa folder, set `"carpetaAC"` in `simdash.json` so it reads `ui_car.json`. For a specific car, pick the theme and **Pin to this car**.

## First test (checklist)

What could not be tested without Windows, in the order it makes sense to do it:

1. Open `simdash.exe`, allow the firewall on **private networks**, open the QR on the phone: it shows "Waiting for the game" ("Waiting for Assetto Corsa" with `"juego": "ac"`).
2. Get on track: speed, gear, RPM, shift lights, tyres and fuel move with the car. Check that pressures/temperatures match AC's apps.
3. In the simdash console: "CSP SimDash app detected". In game, the SimDash window says "Sending". Turn on lights, high beams, indicators, hazards and wipers in the car and see the telltales on the phone (also **online on No Hesi**).
4. Buttons with AC in the foreground: lights, high beams, indicators, hazards, wipers, horn (hold), camera, virtual mirror, TC/ABS. The console shows `⌨ key → acs` on every press.
5. Bind **F13** (flash), **F14** (CSP pit limiter) and **F15** (look back) in Content Manager with the phone trick, and test them.
6. Music with Spotify or YouTube playing: title, cover, play/pause, next, volume.
7. Mirror: Adjust area over the virtual mirror, save, and see whether the latency is acceptable while driving.
8. Themes: with the Civic Type R, a BMW M, an Audi RS, the Evo and the Supra, the console says "Theme: … (car). … from ui_car.json" when you get on track and the phone switches by itself. Also try a mod with an odd name, pin a theme from the theme picker and check it is remembered when you come back with that car.
9. OBS: with the WebSocket server on and the password in `simdash.json`, the console says "OBS conectado". On the phone (OBS screen): Record/Stop (time in the top bar), switch scene, Mic, turn the replay buffer off and tap OBS clip ("Turn on replay buffer" appears), turn it on and save a clip. Close OBS and reopen it: it reconnects by itself.
10. Optional: HTTPS certificate and installing as an app; virtual gamepad with ViGEmBus.

## Development (without Windows)

Want to contribute? Start with [CONTRIBUTING.md](CONTRIBUTING.md).

Requires the .NET 10 SDK (Windows works too; if you installed it with `dotnet-install` in your user folder, point `DOTNET_ROOT` there).

**Live reload (`--dev`)**: serves the web files from the repository folder (`src/SimDash/web`), watches them and, when you save a file, notifies connected phones over the same WebSocket: CSS is swapped without reloading and anything else reloads the page. It only exists with `--dev`; without it (as in the normal exe) the web files are embedded and nothing is watched. With `--puerto 8080` the phone keeps using its usual address (close the installed simdash.exe first).

```sh
# Web development with the phone next to you: demo + live reload
dotnet run --project src/SimDash -f net10.0 -- --demo --dev

# Demo mode: made-up telemetry (a car lapping, with shifts, braking, indicators…)
# The phone's buttons change the demo state and are logged to the console instead of pressing keys.
# Demo cars: Supra MKIV, Civic Type R, M3 E46, RS 3 and Lancer Evo IX. Switch them from the theme button →
# "Next car (demo)", or automatically every N seconds with --demo-rotar N.
# --web with an absolute path: "dotnet run" starts the program inside src/SimDash.
dotnet run --project src/SimDash -f net10.0 -- --demo --puerto 18080 --web "$PWD/src/SimDash/web"
dotnet run --project src/SimDash -f net10.0 -- --demo-rotar 20 --puerto 18080
# Forza demo: the same car, sent through the Forza Data Out reader (no telltales, fuel in %, class/PI/handbrake)
dotnet run --project src/SimDash -f net10.0 -- --demo-forza --puerto 18080
# A real Forza dump played back in a loop (simdash --volcar-forza makes them; the test one drives straight)
dotnet run --project src/SimDash -f net10.0 -- --reproducir-forza "$PWD/tests/SimDash.Tests/Fixtures/fh6-gamepass-324.bin" --puerto 18081

# Tests: shared-memory structs against hand-made dumps, keys and scancodes, actions, delta, consumption, config,
# brand/car detection with Kunos and mod ids, theme priority and pinned themes, languages and the new theme fields,
# Forza Data Out packets built by hand (324/331/311/232 bytes and unknown lengths), every field against a real FH6 capture,
# the sample dump and forwarding, UDP on loopback and the AC/Forza choice
dotnet test
# Web tests with Node: languages, button layouts and the Drift screen logic (zones, countersteer, spin, snaps, bests)
cd tools && npm test

# Screenshots in Chromium (no GPU; on Windows it uses Edge, or CHROMIUM=path) at landscape phone size, against the demo:
# every screen in English, one each in Spanish/German/French (docs/capturas/idiomas), the QR page and every theme.
# SHOTS=drift with DRIFT=http://localhost:18081 (a simdash --demo-forza or --reproducir-forza): docs/capturas/drift
cd tools && npm install && node capturas.mjs http://localhost:18080

# The Windows exe (from Linux)
dotnet publish src/SimDash -f net10.0-windows10.0.22621.0 -r win-x64 -c Release -o artifacts/win-x64
```

Layout:

- `src/SimDash/Telemetry/AcStructs.cs` — AC's official shared-memory structs (pack 4, 2-byte `wchar_t`) and the CSP app's.
- `src/SimDash/Telemetry/` — AC reading, demo (with its five cars), delta and consumption, and the loop that sends telemetry.
- `src/SimDash/Themes/` — themes: catalogue, brand/car detection, `ui_car.json` reading and the service that picks themes and saves pinned ones.
- `src/SimDash/temas/` — the built-in themes, one JSON per theme (embedded in the exe).
- `src/SimDash/Input/` — key combinations, scancode table, `SendInput`, virtual gamepad and action queue.
- `src/SimDash/Web/` — WebSocket, web files, certificates, IPs and QR.
- `src/SimDash/Music/` — Windows "now playing" (and a fake playlist for the demo).
- `src/SimDash/Obs/` — OBS: obs-websocket 5 client (password, reconnect, events), the service that sends its state to the phone and a fake one for the demo.
- `src/SimDash/Mirror/` — mirror: screen capture with Windows Graphics Capture, JPEG and its WebSocket (and a fake SVG one for the demo).
- `src/SimDash/web/` — the phone web app (plain HTML/CSS/JS, embedded in the exe); `i18n.js` and `lang/` are the languages.
- `csp/SimDash/` — the CSP Lua app (also embedded in the exe).
- `tests/SimDash.Tests/` — tests.

## License

simdash is released under the [MIT License](LICENSE). Copyright (c) 2026 cybercyriac.

The bundled fonts are under the SIL Open Font License 1.1 and the libraries under their own MIT licenses: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). To report a security problem, see [SECURITY.md](SECURITY.md).
