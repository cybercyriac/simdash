# Windows setup, step by step

**English** | [Español](windows-setup.es.md)

This guide assumes you have never done any of this before. It takes about 15 minutes the first time. You need:

- A PC with **Windows 10 or 11**, **Assetto Corsa**, **Content Manager** and **Custom Shaders Patch (CSP)**. Or **Forza Horizon** (step 12): then the CSP and Content Manager steps do not apply.
- A phone (**Android with Chrome** works best; an **iPhone with Safari** also works, see the notes in each step).
- The phone and the PC on the **same home network** (same router).

If something goes wrong, jump to [Common problems](#13-common-problems).

---

## 1. Download simdash and check it

1. Open <https://github.com/cybercyriac/simdash/releases/latest>.
2. Under **Assets**, click `simdash.exe` to download it.
3. Make a folder of its own, for example `C:\simdash\`, and move `simdash.exe` there. Do not run it from *Downloads*: next to the exe it creates `simdash.json` (keys and options) and the folder `simdash-datos\` (its HTTPS certificate), and you want to find them again.
4. **Check that the file is the real one** (optional, recommended). The release notes list the exe's **SHA-256**. In the folder, click the address bar, type `powershell` and press Enter. In the blue window type:

   ```powershell
   Get-FileHash .\simdash.exe
   ```

   The long `Hash` it prints must be exactly the one in the release notes (upper or lower case does not matter). If it is different, delete the file and download it again; if it is still different, do not run it and [open an issue](https://github.com/cybercyriac/simdash/issues).

## 2. First start: SmartScreen

Double-click `simdash.exe`. A black console window opens: that is simdash. Keep it open while you play (you can minimise it).

The exe is not signed with a paid certificate, so Windows may show a blue box **"Windows protected your PC"**. Click **More info → Run anyway**. It only asks once per version.

If your antivirus complains: simdash presses keys and reads AC's memory, like SimHub or a macro tool. You can check the hash (step 1) or build it yourself from the source code (see the [README](../README.md#development-without-windows)).

## 3. Firewall: private network only

The phone connects to the PC, so Windows has to let simdash receive connections, but **only on your home network**.

1. The first time, Windows asks *"Allow simdash on these networks?"*. Tick **Private networks** only, untick **Public networks**, and click **Allow**.
2. If it did not ask, or the phone cannot connect later: in the simdash folder open PowerShell (as in step 1) and run:

   ```powershell
   .\simdash.exe --firewall
   ```

   It asks for administrator rights and creates one rule: inbound, TCP ports 8080 and 8443, private networks only, only for this `simdash.exe`. To remove it later: `netsh advfirewall firewall delete rule name="simdash"`.

### Set your Wi-Fi (or cable) as a private network

The rule above only works if Windows treats your home network as **private**. To check:

- **Windows 11**: *Settings → Network & internet → Wi-Fi* (or *Ethernet*) → click your network's name (or *Properties*) → **Network profile type: Private network**.
- **Windows 10**: *Settings → Network & Internet → Status → Properties* (under your network) → **Network profile: Private**.

Only do this for your own home network. Leave café, hotel and other public networks as *Public*: there simdash will not be reachable, which is what you want.

## 4. Same network for the phone and the PC

- The phone must be on the **Wi-Fi of the same router** the PC is connected to (by cable or Wi-Fi).
- Not the **guest** Wi-Fi: most routers isolate guests from the rest of the network.
- Turn off **mobile data**-only modes or a **VPN** on the phone while you use simdash, or the phone may try to reach the PC through the internet.
- Some routers have **"AP isolation" / "client isolation"** turned on for Wi-Fi. If nothing works, look for that in the router's settings and turn it off for your main network.

## 5. Find the PC's IP address

When simdash starts, the console prints the address to open on the phone:

```text
  Abre en el móvil: http://192.168.1.50:8080/
```

(The console is in Spanish: *Abre en el móvil* means "open on the phone".) Your numbers will be different; they usually start with `192.168.` or `10.`. If the console also lists *Otras IPs de este PC* ("other IPs of this PC") and the first one does not work, try those.

To see it yourself: open PowerShell and run `ipconfig`. Look under your Wi-Fi or Ethernet adapter for **IPv4 Address**.

Tip: the IP can change when the router restarts. In the router's settings, give the PC a fixed address (*DHCP reservation*), so the phone's shortcut keeps working.

## 6. Connect the phone (QR code)

1. Point the phone's camera at the **QR code** in the simdash console and open the link. On the PC there is also a big QR at `http://localhost:8080/qr` (open it in the PC's browser).
2. Or type the address from step 5 in the phone's browser, for example `http://192.168.1.50:8080/`.
3. Turn the phone **sideways** and tap the screen once: it goes full screen and keeps the screen on.
4. If it says **"Waiting for the game"** (or "Waiting for Assetto Corsa"), the connection works. It comes to life when you get on track.

Before going further, you can test on the PC: open `http://localhost:8080` in the PC's browser. If that works but the phone does not, the problem is the firewall or the network (steps 3 and 4).

## 7. HTTPS certificate (optional, recommended)

Over plain `http://` everything works, but the browser keeps its bar visible and cannot install the page as a real app. With simdash's own certificate you get `https://`, a real app icon and a more reliable "keep screen on". The certificate is created on your PC the first time and is only valid for simdash on your PC.

### Android (Chrome)

1. On the phone open `http://PC-IP:8080/certificado` (or Settings ⚙ on the phone → certificate link). It downloads `simdash-ca.crt`.
2. *Settings → Security & privacy → More security settings → Encryption & credentials → Install a certificate → **CA certificate*** → pick `simdash-ca.crt`. Menu names change by brand: search Settings for "certificate". Android warns that a CA can see your traffic; this one is only used by simdash, and its key never leaves the `simdash-datos\` folder on your PC.
3. Open `https://PC-IP:8443/` (the console shows it) → Chrome's ⋮ menu → **Install app** (or *Add to Home screen*).

### iPhone (Safari)

1. Open `http://PC-IP:8080/certificado` **in Safari** (not in Chrome). Tap **Allow**: *"Profile downloaded"*.
2. *Settings → General → VPN & Device Management* → the **simdash CA** profile → **Install** (it asks for the phone's passcode).
3. *Settings → General → About → **Certificate Trust Settings*** → turn on **simdash CA**. Without this step Safari still says the page is not secure.
4. Open `https://PC-IP:8443/` in Safari → Share button → **Add to Home Screen**.

On iPhone the buttons do not vibrate and Safari has no full-screen button for web pages (iOS does not allow either); opened from the Home Screen icon, the page fills the screen anyway. Android is what simdash is mainly tested on.

**Keep `simdash-datos\` private.** It holds the certificate's private key. Do not share that folder or upload it anywhere. If you think it leaked, delete the folder, restart simdash (it makes a new one) and install the new `simdash-ca.crt` on the phone, removing the old one.

**Pairing the phone.** The first time, the phone can only look: the buttons, music, OBS and the mirror need it paired. Tap **Pair** on the phone and type the 6-digit code shown in the simdash console. The list of paired phones also lives in `simdash-datos\` (`dispositivos.json`, only hashes of their keys); `simdash --dispositivos` shows it and `simdash --olvidar <id>` forgets one. Details in the README, *Pairing and security*.

## 8. CSP and the SimDash Lua app

AC itself does not tell other programs whether your lights, indicators or wipers are on; CSP does. simdash ships a tiny CSP app, **SimDash**, that only reads your own car's state and passes it on.

1. **CSP must be installed**: Content Manager → *Settings → Custom Shaders Patch*. If that page offers to install it, do so.
2. **Lua apps must be allowed**: Content Manager → *Settings → Custom Shaders Patch → GUI* (in some versions *General*) → make sure Lua apps are enabled.
3. **The app installs itself**: when simdash starts, it copies the app to `assettocorsa\apps\lua\SimDash` if it finds AC in Steam. The console says so. If AC is in another folder, close simdash, open `simdash.json` with Notepad and set, for example, `"carpetaAC": "D:\\Games\\steamapps\\common\\assettocorsa"` (with double backslashes), save and start simdash again. If it still cannot find it, it leaves the app in `app-csp\SimDash` next to the exe: copy that `SimDash` folder into `assettocorsa\apps\lua\` yourself.
4. **Check it in game**: open CSP's app bar (move the mouse to the right edge of the screen) → *SimDash*. It should say "Enviando a simdash" ("sending to simdash") with a counter going up. You do not need to keep its window open. The simdash console also says when it detects the app.

Without the app everything else works; only the light, indicator and wiper telltales stay off.

## 9. Bind F13, F14 and F15 in Content Manager (also with a wheel)

Most buttons use AC's and CSP's stock keys (lights `L`, horn `H`, indicators `Alt+←/→`, hazards `Alt+↓`…). Three actions have no stock key, so simdash uses **F13**, **F14** and **F15**: keys Windows understands but no normal keyboard has, so they never clash with anything.

| Phone button | Where in Content Manager | Key |
|---|---|---|
| Flash | *Settings → Assetto Corsa → Controls*, car buttons: **Flash headlights** | `F13` |
| Pit limiter | *Settings → Assetto Corsa → Controls* → **Custom Shaders Patch** section: **Pit limiter** | `F14` |
| Look back | *Settings → Assetto Corsa → Controls*, view: **Glance back** | `F15` |

**How to bind them (the phone trick):**

1. Start simdash and open the page on the phone (*Buttons* screen).
2. In Content Manager, go to the control (for example *Flash headlights*) and **click its keyboard slot**: it waits for a key.
3. **Tap the button on the phone** (*Flash*). simdash presses F13 into the active window, which is Content Manager, and it gets bound.
4. Repeat for *Pit limiter* (F14) and *Glance back* (F15). Click **Save** if your CM version has a save button for controls.

**With a wheel:** in Content Manager's controls, with input method *Wheel*, each action has a slot for the **wheel button** and a separate one for the **keyboard**. Put F13/F14/F15 in the **keyboard** slot; your wheel buttons keep working as before. If you only see one slot, look for a *Keyboard* tab or column in the same Controls page. Do not bind the phone's key over a wheel button you use.

If CM does not take F13 from the phone: close AC/CM, open `Documents\Assetto Corsa\cfg\controls.ini` with Notepad, find the action's section and set `KEY=0x7C` (F13), `0x7D` (F14) or `0x7E` (F15).

**When you drive**, keys go to the **window in front**. AC has to be the active window (it normally is). If you click on the simdash console, the buttons press keys there.

If you run AC or Content Manager **as administrator**, Windows blocks keys from normal programs: run simdash as administrator too (the console warns you when this happens).

## 10. OBS (optional)

To save clips, record and switch scenes from the phone with **OBS Studio 28 or newer**:

1. In OBS: *Tools → WebSocket Server Settings* → tick **Enable WebSocket server**, port `4455`, keep **Enable Authentication** ticked, click **Show Connect Info** and copy the **password**.
2. Close simdash. Open `simdash.json` with Notepad and put the password in the `"obs"` section:

   ```json
   "obs": { "activo": true, "host": "127.0.0.1", "puerto": 4455, "password": "paste-it-here", "micro": "" }
   ```

   Save and start simdash. The console says "OBS conectado" when it connects.
3. For **OBS clip** (the last seconds as a video): OBS *Settings → Output* → enable the **Replay Buffer** and set its maximum time (30–60 s). In *Simple* mode the recording quality cannot be "Same as stream". Start the replay buffer each time you open OBS (or from the phone).

OBS does not need any firewall rule when it runs on the same PC. More details: [OBS in the README](../README.md#obs).

## 11. Start simdash with Windows (optional)

1. Press **Win + R**, type `shell:startup` and press Enter. A folder opens.
2. In another window, right-click `simdash.exe` → *Show more options* (Windows 11) → **Create shortcut**.
3. Move that shortcut into the startup folder.

simdash will open its console at every login. To stop it, delete the shortcut. If you need it to run as administrator (see step 9), use the *Task Scheduler* instead: *Create Task → Triggers: At log on → Actions: start `simdash.exe`* and tick **Run with highest privileges**.

## 12. Forza Horizon (optional)

simdash also reads Forza Horizon 4/5/6 (and Forza Motorsport) through the game's **Data Out** telemetry. You do not have to choose anything in simdash: by default (`"juego": "auto"` in `simdash.json`) it reads Forza while its data arrives and Assetto Corsa otherwise.

1. In the game: *Settings → HUD and Gameplay* → **Data Out**: On, **Data Out IP Address**: `127.0.0.1`, **Data Out IP Port**: `5301`. If the game asks for a **packet format** (Forza Motorsport), choose **Dash**.
2. Start simdash and drive. The console says `Forza: llega Data Out a 127.0.0.1:5301 …` and the phone shows a **FORZA** chip next to the car. Forza sends nothing in menus or in pause: the phone then says Forza is in a menu and keeps the Forza buttons (with Esc, Space and arrows for the menus) while the game is open.
3. **Firewall**: nothing to do when the game runs on the same PC (local traffic to `127.0.0.1` is not filtered). Only if Forza runs on another PC or an Xbox, set `"ip": "0.0.0.0"` in the `"forza"` section, put the PC's IP (step 5) in the game, and allow the port in an administrator console:
   `netsh advfirewall firewall add rule name="simdash forza" dir=in action=allow protocol=UDP localport=5301 profile=private`
4. **Microsoft Store / Game Pass version** only: Store apps cannot send to `127.0.0.1` without an exemption. If the console never shows `Forza: llega Data Out…`, open PowerShell as administrator, run `Get-AppxPackage *Forza* | Select-Object Name, PackageFamilyName` and then `CheckNetIsolation LoopbackExempt -a -n="<that PackageFamilyName>"`. The Steam version does not need this.

5. **Buttons**: with Forza the phone shows the **Forza buttons** (`"accionesForza"` in `simdash.json`), already set to the Forza Horizon 6 stock keyboard keys (source: [techwiser.com/forza-horizon-6-controls](https://techwiser.com/forza-horizon-6-controls/)). Check them once in the game in **Settings → Controls → Remap** and, with Forza in front, tap **Map** on the phone: the map should open. If you changed a key in the game, write yours in `"teclas"`. Lights and GPS have no stock key in FH6; use the three **Custom** slots for keys you bind yourself.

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
| Next / previous station | `radio_sig`, `radio_ant` | `Oemplus` (=) / `OemMinus` (-): the two keys left of Backspace, by position | tap |
| Activate | `activar` | `Enter` | tap |
| Back / Pause (menus) | `menu_esc` | `Escape` | tap |
| Space (menus) | `menu_espacio` | `Space` | tap |
| Up / Down / Left / Right (menus) | `menu_arriba`, `menu_abajo`, `menu_izq`, `menu_der` | `Up`, `Down`, `Left`, `Right` | tap |
| Custom 1–3 | `personalizado_1` … `personalizado_3` | *(none)* | tap |

   Keys, not the virtual gamepad: with a wheel connected, Forza switches its active device (and can switch the control profile mid-drive) as soon as it sees a gamepad button; the keyboard lives alongside the wheel. Details and limits: [Forza buttons in the README](../README.md#forza-buttons).

Why `5301` and not `5300`: the official Forza Horizon 6 documentation says to avoid ports 5200–5300, which the game uses for its own socket. Any free port works if it is the same in the game and in `simdash.json` → `"forza"` → `"puerto"`.

**What you get with Forza and what not (compared with AC)**: speed, gear, RPM, shift lights with the car's real maximum RPM, throttle/brake, handbrake, lap times, laps, race position, fuel **in %**, tyre temperatures and the G-meter; plus what AC does not show: each tyre's slip and suspension travel (where AC shows the pressure), power, torque and boost (where AC shows the delta), and steering and clutch. Not available in Forza's data: light/indicator/wiper/TC/ABS/pit telltales (hidden), live delta, the car's name and track, and **tyre pressures**: Data Out has no such field, so simdash neither shows nor invents them. Themes: Forza only gives a car number, so you get the default theme or the one you pick and **pin** for that car. The buttons switch to the Forza list (step 5). Full table and sources of the packet format: [Forza Horizon in the README](../README.md#forza-horizon). The FH6 packet layout comes from its official documentation and was checked with a real capture (Game Pass version): if the console says `paquete de N bytes, una longitud que simdash no conoce`, please open an issue with that line. To see what your game sends field by field, start `simdash --volcar-forza` once and drive for a few seconds: it leaves the packets and a summary (`forza-muestras-….txt`) in `simdash-datos`.

## 13. Common problems

- **Windows says "Windows protected your PC"**: *More info → Run anyway* (step 2).
- **The phone does not load the page**:
  - Try `http://localhost:8080` in the PC's browser first. If that does not work, simdash is not running or another program uses port 8080 (the console says so; change `"puerto"` in `simdash.json`).
  - Same router, not the guest Wi-Fi, no VPN on the phone (step 4).
  - The PC's network is **Private** (step 3) and the firewall rule exists (`simdash --firewall`).
  - Use the IP the console prints, not an old one (step 5).
- **The page loads but stays on "Waiting for the game"**: no session yet. It connects when you are on track. With Forza: Data Out on, same IP and port in the game and in `simdash.json`, and you have to be driving (step 12).
- **The page says "No connection to the PC" after the PC slept or the Wi-Fi dropped**: it reconnects by itself within a few seconds. If the PC's IP changed, scan the new QR.
- **Buttons vibrate but nothing happens in game**: AC is not the active window; the key in CM is not the one in `simdash.json`; or AC runs as administrator and simdash does not.
- **A button says "no key"**: that action has `"teclas": ""` in `simdash.json`.
- **Light/indicator telltales stay off**: the CSP app is not loaded (step 8).
- **simdash closes at start with an error about `simdash.json`**: there is a typo in the file. The console says which line. Fix it, or rename the file and simdash creates a fresh one.
- **The `https://` address shows a certificate warning**: the certificate is not installed or (iPhone) not trusted (step 7). The plain `http://…:8080` address always works.
- **OBS screen says "OBS isn't open"** with OBS open: the WebSocket server is off in OBS or the port is not 4455. **"Wrong password"**: copy it again from *Show Connect Info* (step 10).
- **The mirror is black**: run AC in *borderless window* mode and turn on AC's virtual mirror (F11).

Still stuck? [Open an issue](https://github.com/cybercyriac/simdash/issues/new/choose) and paste what the simdash console says (blur your IP if you want).
