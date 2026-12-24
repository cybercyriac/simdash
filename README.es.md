# simdash

[English](README.md) | **Español**

Dashboard y botonera de **Assetto Corsa** (y **Forza Horizon**) en el móvil. Un programa en el PC (`simdash.exe`) lee la telemetría del juego y sirve una web en tu red de casa. Pulsa teclas cuando tocas los botones del móvil, te deja manejar la música del PC, lleva al móvil una parte de la pantalla del PC (el retrovisor) y controla **OBS** (clips, grabación, escenas, micro) sin soltar el volante.

| Conducción | Botonera |
|---|---|
| ![Conducción](docs/capturas/1-conduccion.png) | ![Botonera](docs/capturas/2-botonera.png) |
| **Testigos encendidos** (warning, limpias, ABS actuando) | **Música** |
| ![Testigos](docs/capturas/3-testigos.png) | ![Música](docs/capturas/4-musica.png) |
| **Retrovisor** (demo) | **Ajustar la zona del retrovisor** |
| ![Retrovisor](docs/capturas/5-retrovisor.png) | ![Ajustar zona](docs/capturas/6-ajustar-zona.png) |
| **Ajustes** | **Esperando al juego** |
| ![Ajustes](docs/capturas/7-ajustes.png) | ![Esperando](docs/capturas/8-espera.png) |
| **OBS** (demo: grabando, replay buffer encendido) | **Clip OBS con el replay buffer apagado** |
| ![OBS](docs/capturas/obs/1-obs.png) | ![Replay apagado](docs/capturas/obs/2-replay-apagado.png) |

Hecho para **AC clásico + Content Manager + Custom Shaders Patch (CSP)**, pensando en servidores **No Hesi** (tráfico, autopista, coches de calle con luces, intermitentes y limpias). Funciona igual en cualquier sesión, online u offline. **Forza Horizon** también funciona, con su telemetría Data Out y menos detalles: mira [Forza Horizon](#forza-horizon).

---

## Qué necesitas

- PC con **Windows 10/11** y Assetto Corsa con Content Manager y CSP.
- O **Forza Horizon** (4, 5 o 6) / Forza Motorsport con **Data Out** activado (mira [Forza Horizon](#forza-horizon)).
- Móvil **Android con Chrome**, conectado a la **misma Wi-Fi/red** que el PC.
- Nada más: `simdash.exe` lleva todo dentro (no hay que instalar .NET).

## Puesta en marcha

¿Nunca has hecho nada de esto? La [guía de instalación en Windows](docs/windows-setup.es.md) va paso a paso (descarga y hash, SmartScreen, firewall, red, certificado en Android e iPhone, app de CSP, teclas en Content Manager con volante, OBS, arrancar con Windows) y explica los problemas típicos.

1. **Descarga** `simdash.exe` de la [última release](https://github.com/cybercyriac/simdash/releases/latest) y déjalo en una carpeta tuya, por ejemplo `C:\simdash\`. A su lado creará `simdash.json` (teclas y opciones) y `simdash-datos\` (su certificado HTTPS).
   *Opcional, comprueba que es el bueno*: cada release pone el SHA-256 del exe. En PowerShell, `Get-FileHash .\simdash.exe` tiene que dar lo mismo. Las releases posteriores a la v0.6.0 las compila GitHub Actions y llevan una atestación de procedencia firmada: mira [Verificar la descarga](#verificar-la-descarga). O no te fíes del exe y compílalo tú desde el tag de la release (mira [Para desarrollar](#para-desarrollar-sin-windows)).
2. **Ábrelo** con doble clic. Como el exe no está firmado, Windows SmartScreen puede decir «Windows protegió su PC»: *Más información → Ejecutar de todas formas*.
3. **Firewall**: la primera vez, Windows pregunta si deja a simdash usar la red. Marca **solo «Redes privadas»** y acepta.
   - Si no te lo preguntó o el móvil no conecta, abre una consola en la carpeta y ejecuta `simdash --firewall`. Pide permiso de administrador y crea **una** regla: *entrada, TCP, puertos 8080 y 8443, solo perfil privado, solo para este simdash.exe*. No abre nada en redes públicas ni para otros programas. Para quitarla: `netsh advfirewall firewall delete rule name="simdash"`.
   - La red del PC tiene que estar como **privada**: *Configuración → Red e Internet → (tu Wi-Fi o Ethernet) → Propiedades → Tipo de perfil de red: Privada*.
4. **Escanea el QR** que sale en la consola con la cámara del móvil (o escribe la dirección `http://192.168.x.x:8080/`). En el PC tienes el QR en grande en `http://localhost:8080/qr`.
   La primera vez, el móvil **solo puede ver** hasta que lo emparejes: toca **Emparejar** y teclea el código de 6 cifras que sale en la consola (ver [Emparejamiento y seguridad](#emparejamiento-y-seguridad)).
5. **Ponlo en horizontal** y toca la pantalla una vez: se pone a pantalla completa y deja de apagarse.
6. **Añádelo a la pantalla de inicio**: menú ⋮ de Chrome → *Añadir a pantalla de inicio*. Mira [Instalarla como app](#instalarla-como-app-de-verdad) para que se abra sin barra del navegador.
7. **Arranca una sesión** en Content Manager. El móvil se enciende solo.

La consola de simdash va contando lo que pasa: AC conectado, coche y pista, móviles conectados, app de CSP detectada…

> **Importante:** las teclas van a la **ventana activa**. AC tiene que estar en primer plano (que es lo normal mientras conduces). Si haces clic en la consola de simdash o en otra ventana, los botones pulsarán allí.

### Verificar la descarga

La atestación demuestra que ese `simdash.exe` exacto lo compiló el [workflow de release](.github/workflows/release.yml) de este repositorio a partir de su código público, y no el PC de alguien. Las releases hasta la v0.6.0 se compilaron a mano y no la tienen. Con la [CLI de GitHub](https://cli.github.com) instalada y la sesión iniciada (`gh auth login`), en la carpeta del exe:

```sh
gh attestation verify simdash.exe --repo cybercyriac/simdash
```

Tiene que decir `Verification succeeded!`. Si falla, no abras el exe: descárgalo otra vez de la página de releases y, si sigue fallando, avisa (mira [SECURITY.md](SECURITY.md)). La atestación dice de dónde sale el exe; no es una firma de Windows, así que SmartScreen puede seguir avisando.

## La app de CSP (testigos de luces e intermitentes)

La memoria compartida de AC (la que usan SimHub, CrewChief…) no dice nada de luces, largas, intermitentes, warning ni limpias. Eso solo lo sabe CSP. Por eso simdash trae una mini‑app de CSP, **SimDash**, que lee el estado de tu coche y se lo pasa a simdash.exe:

- Al arrancar, simdash la **copia sola** a `assettocorsa\apps\lua\SimDash` si encuentra AC en Steam (o en `"carpetaAC"` de `simdash.json`). Si no lo encuentra, la deja en `app-csp\SimDash` junto al exe para que la copies tú a `assettocorsa\apps\lua\`.
- **No hace falta abrirla**: se carga sola con AC. Si quieres comprobarla, en el juego, barra de apps de CSP → *SimDash*: enseña «Enviando a simdash» y qué luces ve.
- Si no la ves en la barra, revisa que las apps Lua de CSP estén activas (Content Manager → Ajustes → Custom Shaders Patch → GUI).
- Sin ella todo lo demás funciona; solo se quedan apagados los testigos de luces/intermitentes/limpias, y en Ajustes (⚙) del móvil lo pone.

## Forza Horizon

simdash también lee **Forza Horizon** (y Forza Motorsport) con la opción **Data Out** del juego: el juego manda su telemetría por UDP a una IP y un puerto, y simdash escucha ahí. La web del móvil, los temas, los idiomas, la botonera y OBS funcionan igual que con AC. Una etiqueta **AC / FORZA** junto al nombre del coche dice qué juego se está leyendo.

![Forza en el móvil: una captura real de FH6 reproducida](docs/capturas/forza/1-conduccion.png)

> **Comprobado con una captura real de Forza Horizon 6** (versión Xbox/Game Pass de PC): paquetes de 324 bytes con el formato de la documentación oficial (fuentes abajo); la captura es un fixture de los tests. FH6 manda `IsRaceOn = 0` mientras conduces fuera de una carrera (en libre), así que simdash solo considera «sin conducir» un paquete con el motor parado y el coche quieto. El lector sigue siendo tolerante: elige el formato por la **longitud del paquete** (232 bytes «Sled», 311 «Dash» de Forza Motorsport 7, **324 Forza Horizon 4/5/6**, 331 «Dash» de Forza Motorsport 2023). Cualquier otra longitud se lee con el formato que tenga sentido (comprueba que velocidad, gasolina y neumáticos sean creíbles) y la consola lo dice **una vez**: `Forza: paquete de N bytes, una longitud que simdash no conoce…`. Si ves esa línea, [abre un issue](https://github.com/cybercyriac/simdash/issues/new/choose) con el número.

### En el juego

1. *Ajustes → HUD y juego* (en inglés *Settings → HUD and Gameplay*; en Forza Motorsport, *Gameplay & HUD → UDP Race Telemetry*).
2. **Data Out**: activado. **Data Out IP Address**: `127.0.0.1`. **Data Out IP Port**: `5301`.
3. **Data Out Packet Format** (solo lo pide Forza Motorsport): **Dash**. Forza Horizon tiene un único formato fijo. Con «Sled» no hay marcha, pedales, vueltas ni gasolina, y el móvil lo avisa.
4. Conduce. Forza solo manda datos **mientras conduces**: en menús, pausa, repeticiones o rebobinado no manda nada. Entonces el móvil dice que Forza está en un menú, y la botonera de Forza sigue en pantalla para moverte por los menús.

La consola de simdash dice `Forza: llega Data Out a 127.0.0.1:5301 (324 bytes, formato Forza Horizon)` al llegar el primer paquete, y luego el coche (`Forza: coche S1 865 · #2187 …`).

**Por qué el puerto 5301 y no el 5300 de siempre**: la documentación oficial de Forza Horizon 6 pide evitar los puertos 5200–5300, porque el juego abre su propio socket de salida en algún puerto de ese rango. Si ya usas otro puerto (SimHub, otra app…), cámbialo en los dos sitios: el juego y `simdash.json`.

### En `simdash.json`

```json
"juego": "auto",
"forza": { "activo": true, "ip": "127.0.0.1", "puerto": 5301, "reenviar": "", "volcarPaquetes": 0 }
```

- `"juego"`: `"auto"` (por defecto) lee Forza mientras lleguen sus paquetes (y 5 s después de que paren) y, si no, Assetto Corsa. Mientras el juego de Forza esté **abierto** (FH4/FH5/FH6, FM7, FM 2023), Forza sigue siendo el juego activo aunque no lleguen datos, en menús o en pausa: el móvil mantiene la botonera de Forza y dice que Forza está en un menú. Vuelve a AC cuando AC manda datos o Forza se cierra; cada cambio queda en el [log](#log); `"ac"` solo AC (ni siquiera abre el puerto UDP); `"forza"` solo Forza. Para una vez: `simdash --juego forza`.
- `"forza"` → `"activo"`: `false` deja de escuchar a Forza en el modo automático.
- `"forza"` → `"ip"`: `127.0.0.1` si el juego va en este PC. Forza en otro PC o en una Xbox: pon aquí `"0.0.0.0"`, en el juego la IP del PC, y abre el puerto en el firewall (abajo).
- `"forza"` → `"puerto"`: el mismo puerto que en el juego.
- `"forza"` → `"reenviar"`: `"IP:puerto"` al que reenviar cada paquete tal cual (por ejemplo `"127.0.0.1:5302"`), para usar otra app de telemetría a la vez que simdash: el juego solo manda a un sitio. Vacío (por defecto) = no se reenvía. simdash no acepta su propio puerto, que haría un bucle.
- `"forza"` → `"volcarPaquetes"`: guarda los N primeros paquetes con el coche en marcha (ver [Volcado de muestras](#volcado-de-muestras-qué-manda-forza-de-verdad)). `0` (por defecto) = no.

### Firewall y versión de Microsoft Store

- **Mismo PC (`127.0.0.1`)**: no hace falta ninguna regla; Windows no filtra el tráfico local (loopback).
- **Forza en otro aparato**: permite el puerto UDP en redes privadas, en una consola de administrador:
  `netsh advfirewall firewall add rule name="simdash forza" dir=in action=allow protocol=UDP localport=5301 profile=private`
- **Versión de Microsoft Store / Game Pass**: las apps de la Store no pueden mandar a `127.0.0.1` si no se les da una excepción. Si la consola nunca dice `Forza: llega Data Out…`, en un PowerShell de administrador:

  ```powershell
  Get-AppxPackage *Forza* | Select-Object Name, PackageFamilyName
  CheckNetIsolation LoopbackExempt -a -n="<el PackageFamilyName de la línea anterior>"
  ```

  La versión de Steam no lo necesita.

### Qué funciona con Forza, frente a AC

| | Assetto Corsa | Forza |
|---|---|---|
| Velocidad, marcha, RPM | sí | sí |
| Luces de cambio | limitador del coche (app de CSP) o maxRpm de AC | el máximo real del coche que trae el paquete (`EngineMaxRpm`) |
| Barras de acelerador y freno | sí | sí |
| Freno de mano | — | testigo |
| Tiempo de vuelta, última, mejor, vueltas, posición | sí | sí (en carreras; en libre suelen ser 0) |
| Delta en vivo | sí (calculado) | no: Data Out no dice por dónde vas en la vuelta. En su lugar, el recuadro **Potencia**: potencia (CV, o kW: toca el recuadro), par, presión del turbo y una barra frente a la potencia más alta vista con ese coche |
| Combustible | litros, L/100 km, vueltas que quedan | **% del depósito**, %/100 km y %/vuelta (si la prueba gasta gasolina) |
| Temperatura de neumáticos | sí | sí (Forza la manda en °F; se ve en °C) |
| Presiones de neumáticos | sí | **no: Data Out no tiene campo de presión de neumáticos** (no es que llegue a 0, es que no existe). En su lugar, bajo cada temperatura: el **deslizamiento** de la rueda (`TireCombinedSlip`: 0 = agarre total, 1 = al límite; ámbar desde 0,6, rojo desde 1), y una barra en el lado de fuera con el **recorrido de su suspensión** (roja si hace tope). El móvil lo explica una vez con un mensaje |
| Temperatura de frenos | sí | no |
| Dirección y embrague | — | una casilla de la franja: barra de dirección desde el centro y barra de embrague |
| Medidor de G | sí | sí |
| Testigos de luces, largas, intermitentes, warning, limpias, limitador, TC/ABS | sí (app de CSP) | no: se ocultan. En su lugar la franja enseña clase/PI, freno de mano, dirección/embrague y tracción |
| Nombre del coche, pista, tema por coche/marca | sí | no: Data Out solo da un número de coche (`CarOrdinal`), clase y PI. simdash no tiene tabla de coches de Forza, así que el tema es el de defecto, o el que elijas; **Fijar para este coche** lo recuerda por número de coche |
| Botonera (teclas), música, retrovisor, OBS | sí | sí. La botonera es **una lista aparte con las teclas de fábrica de Forza Horizon 6**: ver [Botonera de Forza](#botonera-de-forza) |

Para probar sin el juego: `simdash --demo-forza` (el coche de la demo, escrito como paquete de Forza Horizon de 324 bytes y leído con el mismo lector; el deslizamiento, la suspensión, la potencia y la dirección se inventan a partir de las G y los pedales de la demo).

### Volcado de muestras: qué manda Forza de verdad

Para ver qué manda un juego sin quitarle el puerto a simdash (solo un programa puede escuchar en él), simdash puede guardar los paquetes crudos él mismo:

- `simdash --volcar-forza` guarda los **600** primeros paquetes (unos 10 s) con el coche en marcha; `simdash --volcar-forza 2000` guarda 2000. Es lo mismo que `"forza"` → `"volcarPaquetes"` en `simdash.json`. Los paquetes de menú (todo a 0) se cuentan pero no se guardan.
- Van a `simdash-datos/forza-muestras-FECHA.bin` (por paquete: 2 bytes con su longitud, little-endian, y el paquete tal cual llegó) y, al lado, un `.txt` con el **resumen de campos**: por campo, en cuántos paquetes no venía a 0 y su mínimo y máximo. La consola avisa al terminar.
- `simdash --forza-resumen fichero.bin` saca el resumen de un volcado sin arrancar nada más.
- `simdash --reproducir-forza fichero.bin` **reproduce un volcado** en bucle, cada paquete a su hora, como si llegara del juego (por el mismo lector; los botones no pulsan teclas). Para probar el móvil, sobre todo la pantalla [Drift](#drift), y sacar capturas con datos de verdad sin tener el juego abierto.
- Para usar otra app a la vez, ver `"reenviar"` arriba.

Lo que traía una captura real de Forza Horizon 6 (60 paquetes en la salida de una carrera, clase A 700, AWD, V8; el fixture de los tests):

| Llega con valores reales | Siempre 0 en esa captura |
|---|---|
| `IsRaceOn`, RPM (actuales, máx. 5200, ralentí 900), aceleración y velocidad (X/Y/Z), velocidad angular, guiñada/cabeceo/balanceo | `WheelOnRumbleStrip`, `WheelInPuddleDepth`, `SurfaceRumble` (ni pianos ni charcos ahí) |
| Por rueda: recorrido de suspensión (normalizado y en metros), deslizamiento longitudinal, ángulo de deriva, deslizamiento combinado, giro de la rueda | `SmashableVelDiff`, `SmashableMass` (nada roto) |
| Número de coche, clase, PI, tracción, cilindros, `CarGroup` | `BestLap`, `LastLap`, `LapNumber` (primera vuelta) |
| Posición (X/Y/Z), velocidad, potencia (634–692 kW), par (1445–2172 N·m), temperatura de neumáticos (°F), turbo (30 psi), gasolina (1,0), distancia | `Brake`, `Clutch`, `HandBrake` (sin pisar) |
| Vuelta actual y tiempo de carrera, posición, acelerador, marcha, dirección, `NormalizedDrivingLine` | `NormalizedAIBrakeDifference` |

En los menús, FH6 manda todo a 0 salvo `TimestampMS`. **Sin presión de neumáticos**: el formato no tiene ese campo en ningún Forza.

### Botonera de Forza

Con Forza, la pantalla **Botonera** enseña su propia lista, `"accionesForza"` en `simdash.json` (mismo formato que `"acciones"`, que sigue siendo la de AC). El móvil cambia de lista solo cuando cambia el juego que se lee. Un `simdash.json` de antes de esta lista la recibe con los valores por defecto la primera vez que arranca simdash (la consola lo dice; como cuando se guarda algo desde el móvil, el fichero pierde sus comentarios).

Las teclas por defecto son las **de fábrica de Forza Horizon 6 en teclado**, según [techwiser.com/forza-horizon-6-controls](https://techwiser.com/forza-horizon-6-controls/) (FH6, mayo de 2026). Compruébalas en el juego en **Ajustes → Controles → Cambiar asignación**: si has cambiado alguna, pon la tuya en `"teclas"`.

| Botón | `id` | Tecla en FH6 | Modo |
|---|---|---|---|
| Claxon | `claxon` | `H` | mantener |
| Rebobinar | `rebobinar` | `R` | mantener |
| Ping / ChaseBreaker | `ping` | `R` | pulsar |
| Cámara | `camara` | `Tab` | pulsar |
| Mirar atrás | `mirar_atras` | `Down` (↓) | mantener |
| Mirar izquierda / derecha | `mirar_izq`, `mirar_der` | `Left` / `Right` (← / →) | mantener |
| Freno de mano | `freno_mano` | `Space` | mantener |
| Modo foto | `modo_foto` | `P` | pulsar |
| Mapa | `mapa` | `M` | pulsar |
| Mini clasificación | `mini_clasificacion` | `L` | pulsar |
| Telemetría | `telemetria` | `T` | pulsar |
| Telemetría anterior / siguiente | `telemetria_ant`, `telemetria_sig` | `PageDown` / `PageUp` (AvPág / RePág) | pulsar |
| ANNA | `anna` | `C` | pulsar |
| Forza Link | `forza_link` | `V` | pulsar |
| Opción 1–4 (ANNA / Forza Link) | `opcion_1` … `opcion_4` | `1` … `4` | pulsar |
| Capota | `capota` | `G` | pulsar |
| Radio siguiente / anterior | `radio_sig`, `radio_ant` | `Oemplus` (=) / `OemMinus` (-): las dos teclas a la izquierda de Retroceso | pulsar |
| Activar | `activar` | `Enter` | pulsar |
| Atrás / Pausa (menús) | `menu_esc` | `Escape` | pulsar |
| Espacio (menús) | `menu_espacio` | `Space` | pulsar |
| Arriba / Abajo / Izquierda / Derecha (menús) | `menu_arriba`, `menu_abajo`, `menu_izq`, `menu_der` | `Up`, `Down`, `Left`, `Right` | pulsar |
| Personalizado 1–3 | `personalizado_1` … `personalizado_3` | *(ninguna)* | pulsar |

- **Botones de menú** (Esc, Espacio y las cuatro flechas, que salen como `ESC`, `␣` y flechas) sirven para moverse por los menús de Forza, donde no manda telemetría. Mientras el juego de Forza esté abierto, el móvil mantiene la botonera de Forza aunque no lleguen datos (ver `"juego"` arriba). A un `"accionesForza"` de una versión anterior se le añaden al final los que le falten al arrancar simdash; los que ya tengas (mismo `id`) no se duplican. Para ocultar uno, `"visible": false`: si lo borras, vuelve.
- Rebobinar y Ping comparten la `R`, como en el juego: lo que hace depende del momento.
- FH6 no trae tecla de fábrica para **luces** ni **GPS**, así que no están en la lista. Los tres **Personalizado** no tienen tecla: asígnale una libre en el juego (F13–F24 no existen en un teclado de verdad y no chocan con nada; pincha la casilla en *Cambiar asignación* y toca el botón del móvil, como con Content Manager) y escríbela en `"teclas"`.
- **Teclas por posición.** Forza lee la tecla física (el scancode), no el carácter que escribe. Por eso la botonera de Forza pulsa cada tecla **donde está en un teclado US**, sea cual sea tu distribución: `Oemplus` (`=`) y `OemMinus` (`-`) son las dos teclas a la izquierda de Retroceso, también en un teclado español, donde escriben `¡` y `'`. Es `"forza"` → `"teclasPorPosicion": true` (por defecto). Con `false`, cada tecla es la que escribe ese carácter con tu distribución, como en la botonera de AC.
- Las flechas, el espacio y el Intro pueden mover también menús o el coche según tu configuración: si un botón hace algo que no querías, cambia su tecla en los dos sitios.

**¿Le llegan teclas simuladas a un juego de Microsoft Store / Game Pass?** simdash pulsa con `SendInput` y **scancodes**, que Windows entrega como un teclado de verdad. Comprobado en Windows 11 con una ventana de prueba que lee el teclado con **GameInput** (la API de entrada de los juegos de la Store y Game Pass) y con Raw Input: todas las teclas de la botonera de Forza llegan con su scancode (las flechas y RePág/AvPág con su prefijo `E0`), igual que con un teclado de verdad. Eso demuestra que llegan a GameInput; que FH6 haga caso se comprueba en el juego: abre el mapa con el botón **Mapa**. Cada pulsación queda en el [log](#log) con la ventana a la que fue, así que si un botón «no hace nada», el log dice si la tecla salió de simdash y adónde. Límites conocidos:

- Las teclas van a la **ventana de delante**: Forza tiene que tener el foco (el móvil nunca se lo quita; un Alt+Tab, sí).
- Windows no deja que un programa normal mande teclas a otro que va **como administrador**. Los juegos de la Store no van así; si has abierto Forza elevado, abre simdash igual.
- Algunos menús reaccionan **al soltar** la tecla: un toque dura `"pulsacionMs"` (70 ms); súbelo si algún menú se pierde toques.

**Mando virtual: solo como alternativa.** El `"boton"` del [mando virtual](#mando-virtual-opcional) también vale en `"accionesForza"`, pero **no es lo de por defecto ni se recomienda con volante**: Forza cambia su dispositivo activo al mando en cuanto ve un botón de mando, y puede cambiar el perfil de controles en mitad de la conducción (ajustes del volante, zonas muertas, force feedback). El teclado convive con el volante sin ese problema. Usa el mando solo si conduces con mando de todas formas, o si de verdad una tecla no le llega a tu juego.

### Fuentes del formato

- [Forza Horizon 6 «Data Out» Documentation](https://support.forza.net/hc/en-us/articles/51744149102611) (oficial): 324 bytes; tras `NumCylinders` mete 12 bytes de Horizon (`CarGroup`, `SmashableVelDiff`, `SmashableMass`) y luego el bloque «Dash»; sin `TireWear`/`TrackOrdinal`; evitar los puertos 5200–5300.
- [Forza Motorsport «Data Out» Documentation](https://support.forza.net/hc/en-us/articles/21742934024211) (oficial): formatos «Sled» y «Dash», campo a campo.
- [geeooff/forza-data-web](https://github.com/geeooff/forza-data-web) (código abierto, Apache-2.0): longitudes 232/311/324/331, los 12 bytes de Horizon en 232–243, marcha 0 = atrás y 11 = punto muerto, clases de Horizon D…X.
- [Foro de Forza: Data Out telemetry variables and structure](https://forums.forza.net/t/data-out-telemetry-variables-and-structure/535984): el paquete de FH4/FH5, con una variante de FH5 de 323 bytes.

### Qué comprobar con Forza Horizon 6 de verdad

Confirmado con la captura real: 324 bytes, el bloque Dash en el byte 244 (su velocidad cuadra con el vector velocidad), RPM máximas del motor, marchas, pedales 0–255, posición en carrera, tiempo de vuelta/carrera y clase 3 = A para PI 700 (FH6 tiene D, C, B, A, S1, S2, R y X; simdash lee el 6 como R, o X con PI 999 como en FH4/FH5). Falta comprobar: los números de marcha atrás/punto muerto (0 y 11 en FH4/FH5), la unidad de la temperatura de neumáticos (los 109–125 de la captura al salir de carrera cuadran con °F), si la gasolina baja, última/mejor vuelta tras una vuelta completa y la excepción de loopback de la versión de la Store.

## Las pantallas

Se cambia de pantalla **deslizando** a los lados o tocando las **pestañas** de arriba (01 Conducción, 02 Drift, 03 Botonera, 04 Música, 05 Retrovisor, 06 OBS). La rueda dentada abre los Ajustes y el icono de barritas, el selector de temas.

### Conducción

- **Luces de cambio** arriba: verdes, ámbar y rojas según suben las RPM; todas en **azul parpadeando = cambia ya**. La marcha se pone azul a la vez (y roja si estás en el corte). El punto de cambio se ajusta en `simdash.json` → `"lucesCambio"` (`"inicio"` y `"cambio"`, en fracción de las RPM máximas). Las RPM máximas salen del limitador real del coche (vía la app de CSP) o, si no, de AC.
- **Reloj central**: RPM, **marcha** y **velocidad**. A los lados, barras de **freno** (izquierda) y **gas** (derecha).
- **Neumáticos**: temperatura del núcleo (color: azul frío, verde en temperatura, ámbar/rojo pasados) y **presión** (toca el panel para cambiar entre psi y bar). Debajo, un **G‑metro**. Con Forza, que no manda presión, en su lugar el deslizamiento y el recorrido de suspensión de cada rueda (ver [Forza](#qué-funciona-con-forza-frente-a-ac)).
- **Delta** contra tu mejor vuelta (con Forza, en su lugar potencia, par y turbo), tiempo de la vuelta actual, última, mejor y número de vueltas. AC clásico no da el delta: lo calcula simdash comparando con tu mejor vuelta en el mismo punto del circuito, así que aparece tras completar **una vuelta entera desde la línea** (la de salida de boxes no cuenta). En No Hesi no hay vueltas, así que ahí verás «—»; lo útil es el combustible.
- **Combustible**: litros, barra del depósito, **consumo en L/100 km y autonomía en km** (la cifra que importa en autopista) y, si das vueltas, litros por vuelta y vueltas que te quedan.
- **Testigos** abajo: intermitentes (parpadean al ritmo del coche), cortas, largas, antinieblas/extra A, warning, limpias (con su velocidad), limitador de boxes, TC y ABS (gris = activo esperando, ámbar = actuando ahora; el número es el nivel).

### Drift

Pensada para mirarla de reojo conduciendo, primero en Forza Horizon 6: números grandes y colores, nada que leer. Con el mismo aspecto que Conducción (paneles con esquinas cortadas, los colores y números del tema), en horizontal y **en vertical** (el móvil de pie junto al volante).

![Pantalla Drift](docs/capturas/drift/1-drift.png)

| En vertical | Resumen, en vertical | Trompo, en vertical |
|---|---|---|
| ![Drift en vertical](docs/capturas/drift/1-drift-v.png) | ![Resumen en vertical](docs/capturas/drift/4-resumen-v.png) | ![Trompo en vertical](docs/capturas/drift/5-trompo-v.png) |

Más: [corto de contravolante](docs/capturas/drift/2-corto.png), [pasado de la zona](docs/capturas/drift/3-pasado.png), [resumen y mejores](docs/capturas/drift/4-resumen.png), [aviso de trompo](docs/capturas/drift/5-trompo.png), [latigazo](docs/capturas/drift/6-latigazo.png) (todas con la demo de Forza, `--demo-forza`) y [una captura real de FH6 reproducida](docs/capturas/drift/0-fh6-real.png) (`--reproducir-forza`; esa captura va en recta, así que 0°). La pantalla de antes de este rediseño (0.6.0) está en [docs/capturas/drift/antes](docs/capturas/drift/antes).

- **Ángulo de derrape**, grande en el centro, con un medidor en semicírculo de segmentos como el cuentarrevoluciones: las bandas van teñidas (oscuro por debajo de la zona buena, **verde en la zona buena**, 25–50° por defecto, **rojo al pasarse**) y se encienden de 0° hasta el ángulo actual con el color de la zona en la que estás. La marca blanca es el morro del coche respecto a hacia dónde va; bajo el número, la zona buena.
- **Contravolante**, la barra de la franja de abajo: la marca **blanca** es tu volante y el recuadro **verde**, el ideal para ese ángulo. El hueco entre los dos se pone **ámbar si vas corto** de contravolante y **azul si te pasas**.
- **Acelerador** (verde) y **freno de mano** (rojo), barras segmentadas como la de gasolina, bajo las traseras. AC no tiene freno de mano en su memoria compartida: esa barra queda apagada.
- **Ruedas traseras** (panel de la izquierda, las casillas de Neumáticos alrededor del cochecito): cuánto desliza cada una (1,0 = al límite). Gris = agarre, ámbar = al límite, el color de acento del tema (naranja por defecto) = deslizando. Cuando **recuperan el agarre de golpe** sin haber salido del derrape, parpadean en **cian** con un marco cian alrededor de la pantalla: el coche va a dar el latigazo.
- **Aviso de trompo**: toda la pantalla parpadea en **rojo** (y el móvil vibra) cuando el coche gira más deprisa de lo que tu contravolante puede corregir.
- **Al acabar cada derrape**: *Último derrape*, a la derecha, enseña su **ángulo máximo**, la **duración** y una **marca verde si ha sido limpio** (sin aviso de trompo, sin latigazo y sin pasarse de la zona buena) o una **cruz roja**, con una barra de 0–90° que marca la zona buena. Mientras derrapas enseña el que va. Debajo, en *Mejor*, el mejor derrape limpio de la **sesión** (desde que se abrió la página) y de **hoy** (se guarda en el móvil hasta medianoche), como ángulo máximo · duración, en morado como la mejor vuelta. El número en morado y *Nuevo mejor*: el último ha sido mejor marca.

**Ajustes → Drift** (por móvil): la zona buena (desde–hasta, en grados), el **bloqueo de dirección** del coche en grados (Forza no lo manda; 45° vale para empezar, los coches de drift llegan a 60° o más) y *Reiniciar sesión*. La pantalla se puede apagar por móvil como las demás (*Ajustes → Pantallas → Drift*): el PC deja de mandarle sus datos.

Cómo se calcula (reglas sencillas, para que sepas qué estás viendo):

- **Ángulo** = `atan2(lateral, longitudinal)` de la velocidad del coche en sus propios ejes (Forza `VelocityX/Z`, AC `localVelocity`), en grados. Por debajo de **20 km/h** vale 0 (parado o maniobrando, la velocidad apunta a cualquier sitio; con 3 km/h de histéresis para que no parpadee), y se suaviza con una constante de tiempo de 80 ms. Las dos cosas, en `simdash.json` → `"drift"`.
- **Contravolante ideal** = las ruedas delanteras apuntando hacia donde va el coche, o sea, girar el mismo ángulo que el derrape: `ángulo ÷ bloqueo de dirección` del volante. Con un ±8 % del volante cuenta como bien.
- **Trompo**: la parte de la velocidad de guiñada que no viene de seguir la curva es justo lo deprisa que crece el ángulo. Ya en la zona buena (o pasado), si el ángulo sigue creciendo a más de **45°/s** durante 150 ms con el volante ya en el contravolante ideal (o a tope) y una guiñada de más de 30°/s, más contravolante no lo va a parar. También avisa si el ángulo crece a más de 140°/s hagas lo que hagas, o pasa de 100°.
- **Latigazo**: todavía cruzado (≥ 10°), una trasera que deslizaba (deslizamiento combinado de Forza ≥ 1) vuelve a agarrar (≤ 0,45) en menos de 350 ms. Sin deslizamiento por rueda (AC antiguo), cuenta el ángulo cayendo a más de 120°/s.
- Un derrape empieza a 10°, acaba tras 350 ms por debajo de 6° (o por debajo del umbral de velocidad) y cuenta si ha durado medio segundo y ha llegado a 15°.

```jsonc
"drift": { "activo": true, "velocidadMinKmh": 20, "suavizadoMs": 80 }
```

- `"activo"`: `false` = el PC no calcula ni manda nada de la pantalla Drift.
- `"velocidadMinKmh"`: por debajo de esta velocidad el ángulo es 0.
- `"suavizadoMs"`: suavizado del ángulo (0 = nada). Más = más estable pero con más retraso.

**Assetto Corsa**: la pantalla funciona con los mismos datos (`localVelocity`, `localAngularVel`, `steerAngle` y, en las versiones de AC que lo publican, el `slipAngle` de cada rueda, enseñado como 1 = 8°). Aún sin comprobar con una sesión real de AC: si en AC el contravolante o el ángulo salen al revés, avísalo (coche, versión de AC/CSP y hacia dónde sale).

### Botonera

Botones grandes con vibración al pulsar. Se iluminan con el estado real del coche (luces, largas, intermitentes, warning, limpias, limitador…). Los que pone «mantén» (claxon, ráfagas, mirar atrás) funcionan mientras tienes el dedo encima. Si deslizas empezando encima de un botón, cambia de pantalla sin pulsarlo.

Arriba, mientras estás en la botonera, sigues viendo marcha y velocidad.

#### Layouts de la botonera

*Ajustes → Botonera* elige cómo se colocan los botones. Cada móvil tiene el suyo: uno emparejado lo guarda en el PC (en `simdash-datos/dispositivos.json`, como sus pantallas) y uno sin emparejar, en su navegador.

- **Clásico**: la rejilla uniforme de siempre, en el orden de `simdash.json`. El de por defecto.
- **Volante**: pensado para mirarlo de reojo mientras conduces. Los botones van por **grupos**, cada uno en su zona y con su color (borde, título y la barra de encima de cada botón). Una zona está siempre a la vista: con Forza el **menú**, con una **cruceta** de verdad (Intro en el centro) y un **Esc** grande al lado; con AC los botones del **coche** (luces, intermitentes, claxon, limpias…). Al lado, los del coche con **pestañas** para los demás grupos (vista, ayudas, más, personalizados, grabación): un toque en una pestaña y sus botones ocupan la zona. La pestaña elegida se recuerda. Los que más se pulsan (claxon, intermitentes, warning, rebobinar, freno de mano, Esc) son **el doble de grandes**.
- **Zurdo**: el Volante en espejo, con la zona fija al otro lado.
- **Compacto**: todos los grupos a la vez, cada uno en su zona, con botones más pequeños. Nada que cambiar.

Todos caben en la pantalla sin hacer scroll. Volante, Zurdo y Compacto también funcionan **en vertical** (el móvil de pie junto al volante): la botonera (y [Drift](#drift)) sigue el giro del móvil y las demás pantallas siguen pidiendo ponerlo en horizontal. El Clásico sigue en horizontal, como siempre (y, a pantalla completa o instalada como app, bloquea el móvil en horizontal, Drift incluida).

Para el volante: iconos siempre que se puede, blanco sobre casi negro, un margen alrededor para que un dedo apoyado en el borde del móvil no pulse nada, vibración al apretar y un destello corto cuando sale el toque. Sin emparejar, los botones salen apagados y no hacen nada, como siempre.

| Volante (Forza) | Volante (AC) |
|---|---|
| ![Volante, Forza](docs/capturas/botonera/forza-volante-h.png) | ![Volante, AC](docs/capturas/botonera/ac-volante-h.png) |
| **Compacto (Forza)** | **Zurdo (AC)** |
| ![Compacto, Forza](docs/capturas/botonera/forza-compacto-h.png) | ![Zurdo, AC](docs/capturas/botonera/ac-zurdo-h.png) |

| Volante en vertical (Forza) | Zurdo en vertical (Forza) | Compacto en vertical (AC) |
|---|---|---|
| ![Volante vertical](docs/capturas/botonera/forza-volante-v.png) | ![Zurdo vertical](docs/capturas/botonera/forza-zurdo-v.png) | ![Compacto vertical](docs/capturas/botonera/ac-compacto-v.png) |

El resto de capturas (cada layout, con AC y con Forza, en horizontal y en vertical) están en [docs/capturas/botonera](docs/capturas/botonera). El grupo y el tamaño de cada botón se ponen en `simdash.json` (`"grupo"` y `"tamano"`, ver [Las teclas](#las-teclas-simdashjson)).

### Música

Lo que suena en el PC, sea lo que sea: **Spotify**, YouTube o Spotify web en Chrome/Edge, el reproductor de Windows, Apple Music, Deezer… Cualquier app que salga en el control multimedia de Windows (el que aparece al subir el volumen o en la barra de tareas). simdash lo lee con la misma API de Windows (`GlobalSystemMediaTransportControlsSessionManager`).

- **Carátula** (también de fondo, difuminada), título, artista, disco y de qué app viene.
- **Barra de progreso** con el tiempo.
- **Anterior, play/pausa, siguiente** en grande.
- **Volumen −, silenciar, volumen +**: el volumen general de Windows (teclas multimedia), así que no hace falta salir del juego.

Si suenan varias cosas a la vez, manda la que Windows considera «actual» (la última que empezó a sonar). Si no hay ninguna app registrada, play/siguiente/anterior se mandan como teclas multimedia normales.

### Retrovisor

Una **zona de la pantalla del PC en directo en el móvil**, pensada para el retrovisor virtual de AC (F11, arriba en el centro) aunque vale para cualquier cosa que se vea en pantalla: los retrovisores reales de CSP en la vista de cabina, la pantalla del coche, otra app…

1. En el juego, enciende el **retrovisor virtual** (F11 o el botón «Retrovisor virtual» de la botonera).
2. En el móvil, ve a la pantalla **Retrovisor** (la última) y toca **Ajustar zona**: verás la pantalla entera del PC.
3. **Arrastra el dedo** sobre el retrovisor para marcarlo y toca **Guardar zona**. Se guarda en `simdash.json` → `"retrovisor"` → `"zona"` (en fracciones de pantalla, así que no depende de la resolución).

Cómo funciona: simdash captura la pantalla con **Windows Graphics Capture** (la API de Windows que usa OBS), la tarjeta gráfica recorta solo la zona, se pasa a **JPEG** y va al móvil por su propio WebSocket, siempre la imagen más reciente (si la Wi-Fi se atasca se saltan imágenes en lugar de acumular retraso). **Solo captura mientras tienes abierta la pantalla Retrovisor** en el móvil; el resto del tiempo no gasta nada.

Solo captura **con un juego abierto** (a simdash le llega la telemetría del juego): sin juego el móvil lo dice y no se captura nada, y al cerrar el juego se para. Solo lo ven los móviles [emparejados](#emparejamiento-y-seguridad).

Opciones en `simdash.json` → `"retrovisor"`: `"fps"` (30), `"calidad"` JPEG (70), `"anchoMax"` (960 px; si la zona es más ancha se reduce) y `"monitor"` (-1 = el monitor donde está AC; 0, 1… para elegir otro).

Cosas a saber:

- Necesita **Windows 10 2004** o posterior. En **Windows 10**, mientras se captura Windows dibuja un **borde amarillo** alrededor de la pantalla (lo impone Windows); en **Windows 11** simdash pide quitarlo.
- Si la imagen sale **negra**, pon AC en **ventana sin bordes** en vez de pantalla completa exclusiva (la consola avisa).
- **Retraso**: no lo he podido medir sin Windows. Por cómo funciona (captura + JPEG de unos pocos ms + Wi-Fi) debería quedar en torno a 50–150 ms; con la Wi-Fi de 5 GHz, mejor. Si va a tirones, baja `"fps"` a 20 o `"anchoMax"` a 640.
- Se descartó **WebRTC**: con una zona pequeña casi todo el retraso es la Wi-Fi, y WebRTC exigiría un codificador de vídeo y una negociación que complican mucho el exe para poca mejora. Si el JPEG se queda corto, es el siguiente paso.

### OBS

La última pantalla: **Clip OBS** en grande, **Grabar/Parar** con el tiempo, **Replay buffer** y **Micro**, y las **escenas** de OBS para cambiar con un toque. Todo en el apartado [OBS](#obs).

### Cámara de parking (investigación, no implementada)

- AC y CSP **no publican la imagen de ninguna cámara** para programas externos. El retrovisor virtual (F11) ya es, en la práctica, una cámara trasera, y es lo que usa la pantalla Retrovisor.
- **CSP sí permite fabricar una**: desde Lua, `ac.GeometryShot` dibuja la escena desde una cámara cualquiera (posición, dirección, campo de visión) a una textura (así hacen algunos coches con pantalla de CSP su cámara de marcha atrás), y `:accessData()` trae los píxeles a la CPU. Una app de CSP podría colocar una cámara en el paragolpes trasero y pasar la imagen a simdash por memoria compartida, como ya hace con las luces.
- **El precio**: un render extra de toda la escena en cada fotograma (bajada de FPS, que en No Hesi con tráfico se nota), copiar la imagen de la GPU a la CPU desde Lua, y no sé si los servidores lo permiten online. Por eso no está hecho. Alternativa ya posible: si tu coche tiene pantalla con cámara trasera de CSP visible en la vista de cabina, apunta ahí la zona del retrovisor.

### Ajustes (⚙)

**Idioma** (English, Español, Deutsch, Français), presión en bar o psi, vibración, pantalla siempre encendida, el tema (y botón para cambiarlo), el [layout de la botonera](#layouts-de-la-botonera), la zona buena y el bloqueo de dirección de [Drift](#drift), si este móvil está emparejado, qué **pantallas** enseña (ver [Emparejamiento y seguridad](#emparejamiento-y-seguridad)), estado de la app de CSP y cómo instalar la web como app.

![Ajustes en español](docs/capturas/idiomas/es-ajustes.png)

### Idiomas

La web del móvil está en **inglés, español, alemán y francés**. La primera vez usa el idioma del móvil si es uno de esos cuatro y, si no, inglés. Se cambia en *Ajustes → Idioma* y se queda guardado en ese móvil. Los textos están en [src/SimDash/web/lang](src/SimDash/web/lang) (`en.json`, `es.json`, `de.json`, `fr.json`, todos con las mismas claves); si a un idioma le falta un texto sale el inglés. La consola del PC sigue en español.

| Español (ajustes) | Deutsch (conducción) | Français (botonera) |
|---|---|---|
| ![ES](docs/capturas/idiomas/es-ajustes.png) | ![DE](docs/capturas/idiomas/de-conduccion.png) | ![FR](docs/capturas/idiomas/fr-botonera.png) |

Los nombres de los botones salen de `simdash.json` (`"nombre"` de cada acción). Si es el de fábrica, el móvil lo traduce por el id de la acción (`luces`, `warning`…): simdash manda `"builtin": true` cuando el nombre no se ha tocado. Si lo has cambiado, se ve tal cual lo escribiste en todos los idiomas. Los avisos del PC (sin música, tecla sin asignar…) y el «por qué» del tema llevan un código que el móvil traduce; el texto en español sigue yendo al lado para quien lo lea a mano. Las claves y campos de `simdash.json` no cambian.

## Temas por coche y por marca

El dash se viste según el coche que llevas: colores de la marca, esfera o barra de revoluciones como en su cuadro, tipografía de los números, color, forma y parpadeo de las luces de cambio… Se cambia **solo y en vivo** al cambiar de coche, sin recargar nada.

| Civic Type R | BMW M | Audi RS |
|---|---|---|
| ![Civic Type R](docs/capturas/temas/1-civic-type-r.png) | ![BMW M](docs/capturas/temas/2-bmw-m.png) | ![Audi RS](docs/capturas/temas/3-audi-rs.png) |
| **Lancer Evolution** | **Supra MKIV** | **Por defecto** |
| ![Lancer Evo](docs/capturas/temas/4-lancer-evo.png) | ![Supra MKIV](docs/capturas/temas/5-supra-mkiv.png) | ![Defecto](docs/capturas/temas/6-defecto.png) |

El resto de marcas están en [docs/capturas/temas/marcas](docs/capturas/temas/marcas).

### Cómo se elige

De más a menos importante:

1. **Elegido a mano** en el móvil: dura hasta que cambias de coche.
2. **Fijado para este coche** desde el móvil (se guarda en el PC, ver abajo).
3. **Tema del coche**: Civic Type R, BMW M, Audi RS, Lancer Evolution, Supra MKIV.
4. **Tema de la marca**.
5. **Por defecto** (el de siempre, cian y azul).

La **marca** sale de:

- El `"brand"` (y el `"name"`) de `content\cars\<coche>\ui\ui_car.json`, que simdash lee en el PC del juego. La carpeta de AC la busca en `"carpetaAC"` de `simdash.json`, en Steam o, si AC está abierto, donde esté su `acs.exe`. Muchos `ui_car.json` de mods no son JSON válido (saltos de línea en la descripción, comas de más): da igual, se sacan la marca y el nombre igualmente. Si el `ui_car.json` dice un preparador (Pandem, Rocket Bunny…) que no es una marca con tema, se mira el id.
- Si no, del **id del coche**, también si es un mod sin la marca en el nombre: cada alias de marca que aparece en el id suma 3 y cada modelo que la delata suma 2 (`supra`, `ae86`, `chaser`, `e46`, `m3`, `evo9`, `lancer`, `r34`, `s15`, `rx7`, `22b`, `911`, `huracan`…). Así `srp_supra_jza80_rz` es un Supra MKIV, `wdts_lancer_evo9_mr` un Evo y `ks_mercedes_190_evo2` un Mercedes aunque lleve «evo». Los modelos de cada marca están en su tema (`"modelos"`).

El nombre que sale arriba en el móvil es el de `ui_car.json` si lo hay.

### Desde el móvil

Toca el botón de **tema** (las barritas) de la barra de arriba (o *Ajustes → Tema → Cambiar*):

![Selector de temas](docs/capturas/temas/7-selector.png)

- Arriba: qué tema hay y **por qué** («Por coche: Supra MKIV, marca Toyota según ui_car.json», «Por marca…», «Por defecto: no reconozco la marca de…»), y de dónde salen las RPM de las luces de cambio.
- Toca cualquier tema para **ponerlo a mano** (hasta que cambies de coche). **Volver al automático** lo deshace.
- **Fijar … para este coche**: se guarda en `simdash.json` y se usa siempre con ese coche:

  ```json
  "temas": { "porCoche": { "ks_toyota_supra_mkiv": "ferrari" } }
  ```

  **Quitar el fijado** lo borra. También se puede editar a mano (con simdash cerrado).

### Luces de cambio por coche

Las RPM máximas son las del coche: el **limitador real** que lee la app de CSP; si no está, el **maxRpm** que da AC en su memoria compartida; y solo si AC no da nada, lo máximo visto. simdash no se inventa ninguna cifra; en el selector de temas pone cuál se está usando. El tema decide colores, forma (pastilla, punto, hexágono, segmento, barra) y si se encienden de izquierda a derecha o desde los lados hacia el centro. Dónde empiezan y dónde avisan de cambiar sigue en `"lucesCambio"` de `simdash.json` (en fracción de esas RPM máximas).

### Temas incluidos

| Tema | Tipo | Reloj | Estilo |
|---|---|---|---|
| simdash | por defecto | barra | Dash de carreras: grafito, líneas finas, cortes en ángulo y naranja de seguridad; barra de revoluciones en cuña y luces verde-amarillo-rojo con destello azul. |
| Honda | marca | barra | Cuadro digital del S2000: barra de segmentos ámbar, números de pantalla LCD, rojo Honda. |
| **Civic Type R** | coche (Honda) | barra | Modo +R: blanco Championship sobre negro, rojo Type R, LEDs verde-amarillo-rojo arriba y destello rojo. Civic con «type r», «ctr», EK9, EP3, FD2, FN2, FK2, FK8, FL5. |
| BMW | marca | esfera | Cuadro clásico de noche: iluminación naranja, agujas blancas, esferas negras. |
| **BMW M** | coche (BMW) | barra | Modo M: las tres franjas M (azul claro, azul oscuro, rojo), cursiva, luces M tricolor con destello rojo. M1–M8, 1M, CS, CSL. |
| Audi | marca | esfera | Virtual cockpit: grafito, blanco, rojo Audi en los detalles, tipografía ancha. |
| **Audi RS** | coche (Audi) | barra | Pantalla RS: gris Nardo, panal, barra de cambio verde-amarillo-rojo que parpadea. RS2–RS7, RS Q8, TT RS, R8. |
| Mitsubishi | marca | esfera | Ralliart: negro, plata y rojo, tipografía de rally. |
| **Lancer Evolution** | coche (Mitsubishi) | esfera | Rally: tajo rojo Ralliart, amarillo de faros auxiliares, franja de pegatinas. Lancer, Evo IV–X, TME. |
| Toyota | marca | barra | Toyota GR: negro, blanco y rojo GR, barra de rally del GR Yaris (distintivo «GR»). |
| **Supra MKIV** | coche (Toyota) | esfera | JDM de los 90 de noche: esfera analógica con luz naranja, líneas de pantalla antigua. Supra con MKIV/MK4/A80/JZA80/RZ/2JZ. |
| Nissan | marca | esfera | Nismo: negro, blanco y rojo, pantalla de datos estilo GT-R, luces que se cierran hacia el centro. |
| Mazda | marca | esfera | Cuentavueltas central limpio, gris máquina y rojo Soul Red Crystal. |
| Subaru | marca | esfera | WRX STI: azul WR, dorado, rojo cereza STI, luces de segmentos. |
| Porsche | marca | esfera | Cuentavueltas central blanco sobre negro, rojo Guards; luces a los dos lados que suben en amarillo y parpadean en azul (pantalla Track del GT3). |
| Ferrari | marca | esfera | Amarillo Modena sobre rojo Corsa, luces verde-rojo-azul de volante de F1. |
| Mercedes-AMG | marca | barra | Supersport: plata y negro, verde petróleo, luces que se cierran hacia el centro. |
| Ford | marca | barra | Ford Performance: azul con dos franjas blancas, barra del modo Track del Mustang. |
| Lamborghini | marca | barra | Modo Corsa: giallo sobre negro, cortes muy marcados, luces hexagonales que avisan en verde. |

Ningún tema usa logos: como mucho el nombre en texto (el distintivo de arriba: «TYPE R», «M», «RS», «EVO», «SUPRA»…). Las tipografías son libres (SIL OFL) y van dentro del exe. El formato JSON de los temas no cambia; los campos nuevos (`reloj`, `luces.parpadeoMs`, `luces.porZonas`) son opcionales.

### Añadir o cambiar un tema

Cada tema es un fichero JSON. Para uno tuyo **no hace falta recompilar**: crea la carpeta `simdash-temas` junto a `simdash.exe` y deja ahí el `.json`; con el mismo `"id"` que uno incluido, lo sustituye. Lo más fácil es copiar uno de [src/SimDash/temas](src/SimDash/temas) y cambiarlo. Al arrancar, la consola avisa si alguno está mal y por qué.

```json
{
  "id": "nissan_gtr_r34",
  "nombre": "Skyline GT-R R34",
  "tipo": "coche",
  "marca": "nissan",
  "descripcion": "Lo que se ve en el selector.",
  "insignia": "GT-R",
  "coincide": [["skyline", "bnr34"], ["r34", "bnr34"]],
  "luces": { "zonas": [{ "color": "#7fb2ff", "n": 8 }, { "color": "#c3002f", "n": 4 }], "cambio": "#ffffff", "forma": "punto", "orden": "izquierda" },
  "variables": { "--accent": "#2f7bff", "--gear": "#e9f1ff", "--num": "\"Exo 2\", sans-serif" }
}
```

- `"tipo"`: `"marca"`, `"coche"` o `"defecto"` (solo el incluido).
- **Marca**: `"marca"` (un id corto: `"nissan"`), `"alias"` (cómo aparece la marca en ids, en el `brand` de ui_car.json o en el nombre) y `"modelos"` (palabras que delatan la marca aunque no aparezca). Un `*` al final = «empieza por» (`"honda*"` vale para `hondafk8`); varias palabras = seguidas (`"type r"` vale para `type_r` y `Type R`).
- **Coche**: `"marca"` (la suya) y `"coincide"`: grupos de palabras que se buscan en el id y en el nombre de ui_car.json; se tienen que cumplir **todos los grupos**, y en cada grupo vale **cualquiera**. El ejemplo: «skyline o bnr34» **y** «r34 o bnr34».
- `"luces"`: `"zonas"` de color de fuera a dentro (como mucho 30 luces), `"cambio"` (el color al parpadear «¡cambia!»), `"forma"` (`pastilla`, `punto`, `hexagono`, `segmento`, `barra`) y `"orden"` (`izquierda` o `centro`; con `centro` las zonas son media tira y se reflejan). Opcionales: `"parpadeoMs"` (cada cuánto parpadean al cambiar, de 0 a 1000; 0 = fijas sin parpadear; por defecto 70) y `"porZonas"` (`true` = cada zona se enciende entera de golpe, como las luces de algunos volantes).
- `"reloj"` (opcional): `"esfera"` (cuentavueltas redondo) o `"barra"` (barra de revoluciones en cuña con la marcha grande al lado). Sin él, esfera. Los temas antiguos sin estos campos se siguen leyendo igual.
- `"variables"`: variables CSS de la web; lo que no pongas se queda como en el tema por defecto. Las que hay (con su valor por defecto) están al principio de [src/SimDash/web/app.css](src/SimDash/web/app.css): fondo (`--app-bg`, `--bg`, `--stripe`, `--stripe-h`), paneles (`--panel`, `--panel-pattern`, `--panel-radius`, `--line`), esquinas cortadas (`--cut` el tamaño, `--cut-a` y `--cut-b` el color de la línea del corte de arriba a la izquierda y de abajo a la derecha), tipografía de la interfaz (`--ui`), color de «¡cambia!» (`--led-shift`), textos (`--text`, `--dim`), acentos (`--accent`, `--accent2`, `--hot`), reloj (`--rpm1..3`, `--arc-width`, `--arc-cap`, `--redline`, `--tick…`, `--gauge-face`), marcha (`--gear`, `--gear-glow`, `--gear-font`, `--gear-style`, `--gear-skew`), números (`--num`, `--num-weight`, `--num-scale`), luces apagadas (`--led-off`), botones (`--btn-…`) y distintivo (`--badge-…`). Tipografías incluidas: Sofia Sans Extra Condensed (la de los números por defecto), Barlow Condensed (la de la interfaz), Teko, JetBrains Mono, Orbitron, Rajdhani, Saira Condensed, Michroma, Chakra Petch, Titillium Web, Exo 2 (normal y cursiva), Oswald, Oxanium y Russo One.

Los colores de aviso (testigos, temperatura de neumáticos, delta) no cambian con el tema: verde es bien, ámbar atención y rojo peligro en todos.

## OBS

simdash habla con **OBS Studio** (28 o más nuevo) por **obs-websocket** 5, el servidor que OBS lleva dentro. Desde el móvil:

- **Clip OBS**: guarda en vídeo los últimos segundos (el *replay buffer* de OBS). Al guardarse, el móvil vibra dos veces y dice el nombre del fichero. Si el replay buffer está apagado, sale un botón grande **Activar replay buffer**.
- **Grabar / Parar**, con el tiempo, también en la barra de arriba (**● 2:47** en rojo) en todas las pantallas. **RPL** en verde = replay buffer encendido. Tócalos para ir a la pantalla OBS.
- **Replay buffer** encendido/apagado.
- **Escenas**: la lista de OBS en su orden; la actual, iluminada.
- **Micro**: silenciar/activar el micro de OBS (el de *Ajustes → Audio → Mic/Aux*; si no hay, la primera captura de entrada de audio; o el que digas en `"micro"`).

La botonera lleva además **Clip OBS** y **Grabar OBS** al final.

**Clip CSP no es Clip OBS**: *Clip CSP* (botonera, `Ctrl+Shift+S`) guarda la **repetición de AC** (la que se ve con la cámara de repeticiones del juego); *Clip OBS* guarda un **vídeo** de lo que capture OBS.

Si OBS está cerrado no pasa nada: el resto de simdash sigue igual y se conecta solo cuando abras OBS (y si lo cierras y lo vuelves a abrir). La consola lo cuenta: «OBS conectado (OBS 31.0.2)», «● OBS grabando», «Clip de OBS guardado: Replay … .mkv», «OBS: contraseña incorrecta…».

### En OBS (una vez)

1. **Servidor WebSocket**: *Herramientas → Ajustes del servidor WebSocket*:
   - Marca **Habilitar servidor WebSocket**.
   - **Puerto del servidor**: `4455` (el de fábrica).
   - Deja marcada **Habilitar autenticación**. Pulsa **Mostrar información de conexión** y copia la **contraseña**.
2. **Replay buffer** (para Clip OBS): *Ajustes → Salida*.
   - Modo de salida **Simple**: en *Grabación*, la **Calidad de grabación** no puede ser «Igual que la transmisión» (con esa, OBS no deja usar el replay buffer); pon por ejemplo «Calidad alta, tamaño de archivo medio». Debajo, marca **Habilitar búfer de repetición** y pon el **Tiempo máximo de repetición** (los segundos que guarda cada clip; 30–60 va bien para No Hesi).
   - Modo **Avanzado**: pestaña *Búfer de repetición*, marca **Habilitar búfer de repetición** y pon el tiempo máximo.
   - Los clips van a la **ruta de grabación** de *Ajustes → Salida*, como `Replay 2026-12-12 21-03-11.mkv`.
3. El replay buffer hay que **encenderlo** cada vez que abres OBS (botón *Iniciar búfer de repetición* de OBS, o **Replay buffer** en el móvil). Mientras está encendido guarda en memoria lo último; solo escribe un fichero al tocar **Clip OBS**.

### En `simdash.json`

```json
"obs": { "activo": true, "host": "127.0.0.1", "puerto": 4455, "password": "la-de-OBS", "micro": "" }
```

- `"password"`: la de *Mostrar información de conexión*. Vacía si quitaste la autenticación en OBS.
- `"host"` y `"puerto"`: OBS en este mismo PC (`127.0.0.1`) en el puerto 4455. Si OBS va en otro PC, su IP (y en ese PC, permitir el puerto en el firewall).
- `"micro"`: el nombre exacto de la entrada de audio que silencia el botón **Micro** (como sale en el mezclador de OBS). Vacío = automático.
- `"activo": false`: simdash no intenta conectarse, la pantalla OBS dice «OBS desactivado» y la botonera no lleva los botones de OBS.

Si tu `simdash.json` es de antes, no trae `"obs"`: añádelo a mano (con simdash cerrado) o se usan los valores de arriba **sin contraseña**, y el móvil dirá «OBS pide contraseña».

## Las teclas: `simdash.json`

Cada botón es una acción con una combinación de teclas. simdash las pulsa con `SendInput` usando **scancodes** (como un teclado de verdad: lo ven tanto DirectInput como el resto de Windows), respetando tu distribución de teclado.

Por defecto vienen las teclas **de fábrica de AC y de CSP**. Las acciones que no tienen tecla de fábrica usan **F13, F14, F15…**: son teclas que existen para Windows pero no en ningún teclado normal, así que nunca chocan con nada. Solo hay que asignarlas una vez en Content Manager (siguiente apartado). Esta es la lista de AC (`"acciones"`); Forza tiene la suya, `"accionesForza"`: ver [Botonera de Forza](#botonera-de-forza).

| Botón | Acción (`id`) | Tecla | De dónde sale |
|---|---|---|---|
| Luces | `luces` | `L` | AC · Headlights |
| Largas | `largas` | `Alt+L` | CSP · High/low beams |
| Ráfagas (mantén) | `rafagas` | `F13` | AC · Flash headlights → **asignar en CM** |
| Intermitente izquierdo | `intermitente_izq` | `Alt+Left` | CSP · Left turn signal |
| Warning | `warning` | `Alt+Down` | CSP · Hazards |
| Intermitente derecho | `intermitente_der` | `Alt+Right` | CSP · Right turn signal |
| Claxon (mantén) | `claxon` | `H` | AC · Horn |
| Limpias + / − / off | `limpias_mas`, `limpias_menos`, `limpias_off` | `Alt+NumPad2`, `Alt+NumPad1`, `Alt+NumPad0` | CSP · Wipers |
| Limitador de boxes | `limitador` | `F14` | CSP · Pit limiter → **asignar en CM** |
| Antinieblas (extra A) | `extra_a` | `Alt+NumPad7` | CSP · Extra option A (según el coche: antinieblas, luz extra…) |
| Cámara | `camara` | `F1` | AC · Cambiar cámara |
| Retrovisor virtual | `retrovisor` | `F11` | AC · Virtual mirror |
| Mirar atrás (mantén) | `mirar_atras` | `F15` | AC · Glance back → **asignar en CM** |
| TC + / TC − | `tc_mas`, `tc_menos` | `Ctrl+T`, `Ctrl+Shift+T` | AC |
| ABS + / ABS − | `abs_mas`, `abs_menos` | `Ctrl+A`, `Ctrl+Shift+A` | AC |
| Clip CSP | `guardar_clip` | `Ctrl+Shift+S` | CSP · Guarda la repetición de AC de los últimos 30 s (el vídeo de OBS es **Clip OBS**) |

Cada acción en `simdash.json` es así:

```json
{ "id": "rafagas", "nombre": "Ráfagas", "teclas": "F13", "modo": "mantener", "nota": "AC · Flash headlights: asígnale F13 en Content Manager" }
```

- `teclas`: como las escribe CSP. Modificadores `Ctrl`, `Shift`, `Alt` unidos con `+`. Teclas: letras, `D0`–`D9` (fila de números), `F1`–`F24`, `Left` `Right` `Up` `Down`, `NumPad0`–`NumPad9`, `Add` `Subtract` `Multiply` `Divide`, `Home` `End` `PageUp` `PageDown` `Insert` `Delete`, `Space` `Enter` `Tab` `Escape`, `Oemtilde` y demás `Oem…`. Vacío = sin tecla (el móvil avisa).
- `modo`: `"pulsar"` (un toque) o `"mantener"` (mientras tengas el dedo).
- `visible`: `false` para quitar el botón sin borrar la acción.
- `grupo`: la zona en la que sale el botón en los layouts Volante, Zurdo y Compacto: `"coche"`, `"menu"`, `"vista"`, `"ayudas"`, `"extra"` (más), `"personalizado"`, `"obs"` (grabación) o un **nombre tuyo**, que sale como su propia zona con ese título. De fábrica: luces, intermitentes, claxon, limpias y limitador en `"coche"`; cámara, retrovisor y mirar atrás en `"vista"`; TC y ABS en `"ayudas"`; el clip de CSP en `"obs"`. En Forza: Esc, Intro, Espacio, las flechas, las opciones 1–4 y el mapa en `"menu"`; claxon, rebobinar, freno de mano, ping y capota en `"coche"`; ANNA, Forza Link, telemetría, clasificación y radio en `"extra"`. Un `simdash.json` de antes de los grupos no se reescribe: una acción sin `"grupo"` coge el de fábrica de su `id` (`"personalizado"` si la añadiste tú).
- `tamano`: `"grande"` (el doble en los layouts de volante) o `"normal"`. Sin ponerlo, el de fábrica (grandes: claxon, intermitentes, warning, rebobinar, freno de mano y Esc).
- `boton`: botón del mando virtual (ver más abajo).
- Puedes **añadir acciones**: copia una, cámbiale el `id` y la tecla (p. ej. `"extra_b"` con `"Alt+NumPad8"` para Extra option B de CSP). El orden de la lista es el orden de la botonera.

Otras opciones: `"obs"` (ver [OBS](#obs)), `"puerto"` (8080), `"https"` y `"puertoHttps"` (8443), `"frecuenciaHz"` (envíos por segundo al móvil, 30), `"pulsacionMs"` (cuánto se mantiene una tecla al tocar, 70 ms: AC lee el teclado una vez por fotograma y menos puede perderse), `"mantenerMaxMs"` (seguro: un claxon «atascado» se suelta solo a los 8 s), `"instalarAppCsp"` y `"carpetaAC"`.

Opciones de seguridad: `"emparejamiento"` (true; ver [Emparejamiento y seguridad](#emparejamiento-y-seguridad)) y `"hostsPermitidos"` (otros nombres con los que abres simdash).

Tras editar `simdash.json`, cierra y abre simdash. Si algo está mal escrito, la consola dice qué y en qué línea.

Detalles que ya resuelve simdash: las teclas del teclado numérico funcionan aunque tengas **Bloq Num** apagado; y las teclas `Oem…` se pulsan en la tecla física correcta aunque tu teclado sea español.

## Qué asignar en Content Manager

Solo hace falta para las acciones sin tecla de fábrica (y para cualquiera que hayas cambiado). En Content Manager → **Ajustes → Assetto Corsa → Controles**:

| Botón del móvil | Dónde en Content Manager | Qué asignar |
|---|---|---|
| Ráfagas | Controles de AC, botones del coche: *Flash headlights* / ráfaga de luces | `F13` |
| Limitador de boxes | Sección de **Custom Shaders Patch** (botones extra del parche): *Pit limiter* | `F14` |
| Mirar atrás | Controles de AC, vista: *Glance back* / mirar atrás | `F15` |

**El truco para asignar F13–F15:** con **simdash abierto**, haz clic en el hueco de la tecla en Content Manager (se queda esperando una tecla) y **toca el botón en el móvil**. simdash pulsa F13 en la ventana activa, que es Content Manager, y queda asignada. Haz lo mismo con F14 y F15.

Comprueba de paso que no hayas cambiado las de fábrica (luces `L`, claxon `H`, intermitentes `Alt+←/→`, warning `Alt+↓`, largas `Alt+L`, limpias `Alt+Num0/1/2`). Si las tienes en otras teclas o en botones del volante, pon en `simdash.json` las que uses tú en teclado.

> Si Content Manager no acepta F13 al pulsarlo, se puede poner a mano en `Documentos\Assetto Corsa\cfg\controls.ini`, en la sección de la acción: `KEY=0x7C` (F13), `0x7D` (F14), `0x7E` (F15).

### Mando virtual (opcional)

En vez de teclas, simdash puede pulsar botones de un **mando de Xbox virtual** (útil si alguna acción solo se puede asignar a mando, o si quieres que funcione aunque AC no tenga el foco). Necesita el driver **ViGEmBus** instalado (github.com/nefarius/ViGEmBus/releases). Después:

```json
"mandoVirtual": { "activo": true },
"acciones": [ { "id": "rafagas", "nombre": "Ráfagas", "teclas": "F13", "modo": "mantener", "boton": "RB" }, … ]
```

Botones: `A B X Y LB RB Back Start LS RS Arriba Abajo Izquierda Derecha`. Las acciones con `boton` usan el mando; las demás, teclas. En Content Manager se asignan igual que antes: clic en el hueco y toca el botón en el móvil.

## Emparejamiento y seguridad

Cualquiera en tu Wi-Fi puede abrir la dirección de simdash, así que los botones solo funcionan en **móviles emparejados**. Emparejar lleva unos segundos y se hace una vez por móvil:

1. En un móvil nuevo la web funciona **solo para ver**: la pantalla de conducción, el estado de la música y de OBS, nada que actúe sobre el PC. La botonera lo dice, con un botón **Emparejar** (tocar cualquier botón también lo abre).
2. Toca **Emparejar**. El PC enseña un **código de 6 cifras** en la consola de simdash (y en `http://localhost:8080/qr`, solo si se abre en el propio PC).
3. Tecléalo en el móvil. Listo: el móvil guarda una clave larga y aleatoria (en el almacenamiento del navegador) y la manda cada vez que se conecta.

Sin emparejar, el PC rechaza las pulsaciones, la música, OBS, los cambios de tema y el retrovisor **por su lado**, no solo escondiendo botones. El navegador del propio PC (`localhost`) no necesita emparejarse.

Cómo se protege:

- El código es **de un solo uso**, caduca a los **2 minutos** y se gasta tras **5 intentos fallidos**. Tras **15 códigos equivocados** en 15 minutos, el emparejamiento se bloquea 15 minutos. Pedir el código otra vez reutiliza el vigente, así que no da más intentos.
- El PC solo guarda un **hash** de la clave de cada móvil, en `simdash-datos\dispositivos.json`. Sobreviven a los reinicios.
- **Comprobación de Origin y Host**: el WebSocket y la API solo atienden a la propia web de simdash, y solo si al PC se le llama por su IP, su nombre (también `nombre.local`) o `localhost`. Eso impide que otra web abierta en tu navegador pulse teclas, también con el truco del «DNS rebinding». Si abres simdash con otro nombre tuyo (una entrada en el fichero hosts, el DNS del router), añádelo a `"hostsPermitidos"`: `"hostsPermitidos": ["simdash.casa"]`.

**Ver y olvidar móviles**: `simdash --dispositivos` los lista (id, nombre tipo «Android · Chrome», cuándo se emparejó y cuándo se vio por última vez). `simdash --olvidar <id>` olvida uno y `simdash --olvidar todos`, todos. Funciona con simdash abierto: el cambio se aplica al momento y ese móvil vuelve a solo ver. La página `/qr` abierta en el PC también los lista, con un botón **Olvidar**.

**Pantallas por móvil**: ya emparejado, cada móvil puede apagar las pantallas que no usa en *Ajustes → Pantallas* (Conducción, Drift, Botonera, Música, Retrovisor, OBS). Se guarda en el PC para ese móvil. Una pantalla apagada no solo se esconde: el PC deja de mandarle sus datos a ese móvil y rechaza sus órdenes (con el retrovisor apagado no le llega ni una imagen).

**Desactivar el emparejamiento** (cualquier dispositivo de la red puede con todo, como en versiones anteriores): `"emparejamiento": false` en `simdash.json`. No recomendado.

Si vienes de una versión anterior: los móviles que ya usabas solo tienen que emparejarse una vez.

## Instalarla como app de verdad

Chrome solo deja **instalar** una web (que se abra a pantalla completa, sin barra del navegador, en horizontal y sin que se apague la pantalla con la API oficial) si va por **HTTPS**. En casa no hay dominio, así que hay tres caminos:

1. **Lo fácil (HTTP):** *Añadir a pantalla de inicio* desde `http://…:8080`. Se crea un acceso directo; al abrirlo y tocar la pantalla se pone a pantalla completa y en horizontal, y simdash usa un truco para que la pantalla no se apague. Funciona todo, pero puede verse la barra de Chrome hasta que tocas.
2. **Lo completo (HTTPS con el certificado de simdash, recomendado):** simdash crea su propio certificado para tu PC.
   1. En el móvil abre `http://IP-DEL-PC:8080/certificado` (o Ajustes ⚙ → enlace del certificado). Se descarga `simdash-ca.crt`.
   2. Android: *Ajustes → Seguridad y privacidad → Más ajustes de seguridad → Cifrado y credenciales → Instalar un certificado → **Certificado de CA*** → elige `simdash-ca.crt`. (El nombre exacto del menú cambia según la marca; busca «certificado» en Ajustes.) Android avisa de que una CA puede ver tu tráfico: este certificado solo sirve para el simdash de tu PC y su clave no sale de `simdash-datos\`.
   3. Abre `https://IP-DEL-PC:8443/` (lo pone la consola) → menú ⋮ → **Instalar aplicación / Añadir a pantalla de inicio**.
3. **Alternativa sin certificado:** en Chrome del móvil abre `chrome://flags/#unsafely-treat-insecure-origin-as-secure`, actívalo, escribe `http://IP-DEL-PC:8080` y reinicia Chrome. Luego instala desde `http://…:8080` como en el paso 2.3.

Para que la IP del PC no cambie, fíjala en el router (reserva DHCP). Si cambia, el certificado se rehace solo al arrancar simdash (la CA instalada en el móvil sigue valiendo).

## Anticheat y No Hesi

simdash hace lo mismo que herramientas que se usan a diario en servidores públicos:

- **Lee la memoria compartida oficial** de AC (`acpmf_physics`, `acpmf_graphics`, `acpmf_static`) en solo lectura, como SimHub o CrewChief. No se inyecta en AC, no escribe en su memoria y no toca ficheros del juego (salvo copiar la app de CSP a `apps\lua`; para los temas solo **lee** el `ui_car.json` del coche, como Content Manager).
- **Pulsa teclas** con `SendInput`, como un teclado, un Stream Deck o un programa de macros.
- **El retrovisor captura la pantalla** con Windows Graphics Capture, como OBS o la herramienta Recortes: solo ve la imagen que ya está en el monitor.
- **La app SimDash de CSP** solo lee el estado de tu propio coche (`ac.getCar(0)`) y lo escribe en una memoria compartida con el prefijo `AcTools.CSP.Limited.`, el que CSP permite a cualquier script. No cambia controles, física ni nada del juego.

No conozco ningún ajuste de servidor que bloquee apps Lua de CSP; si algún servidor lo hiciera, solo perderías los testigos de luces.

## Lo que AC/CSP no permiten (o no del todo)

- **Testigos de luces, intermitentes y limpias**: AC no los da; solo con la app de CSP.
- **Delta**: AC clásico no lo da (ACC sí). Lo calcula simdash y necesita una vuelta completa de referencia; en No Hesi no hay vueltas.
- **Nivel de TC/ABS**: AC solo dice si están activos; el nivel y si están actuando en este momento vienen de la app de CSP.
- **Puntuación de No Hesi**, tráfico, etc.: no están en ninguna memoria compartida pública.
- **Las teclas van a la ventana activa**: AC tiene que estar en primer plano. Si ejecutas AC/Content Manager **como administrador**, Windows no deja que un programa normal le pulse teclas: ejecuta simdash también como administrador (la consola avisa si pasa).
- **Ráfagas/limitador/mirar atrás** no tienen tecla de fábrica: hay que asignarlas una vez (ver arriba).

## Log

simdash escribe un log pequeño junto al exe: `simdash-datos/simdash.log`. Lleva los eventos que sirven para encontrar un problema, nunca la telemetría de cada fotograma:

- el arranque: versión, Windows, un resumen de `simdash.json` (la contraseña de OBS nunca se escribe, solo si hay una) y los puertos en los que escucha;
- móviles que se conectan y desconectan, el juego encontrado o perdido (AC, Forza), el primer paquete de Forza, los cambios de `IsRaceOn` de Forza y los paquetes que no son Data Out (contados, unas pocas líneas como mucho);
- **cada botón pulsado**: la acción, la botonera (AC o Forza), la tecla y el resultado (enviada, sin tecla, desconocida o el error de Windows), y la ventana que recibió la tecla;
- OBS conectado o fallando, avisos y errores (con la traza de los errores inesperados).

Cada línea lleva fecha, hora y nivel: `2026-05-20 21:04:13.120 INFO  Botón «mapa» [Forza] toque: M (posición US).` Antes de escribir se quita lo personal: tu usuario de Windows en las rutas pasa a `<usuario>`, las IP de la red solo conservan su último número (`x.x.x.37`) y lo que parezca `password=…` o `token=…` pasa a `***`. Si abres un issue, puedes adjuntarlo.

Escribe en un búfer en memoria que pasa al disco cada segundo (los avisos y errores, en el acto). Al llegar a 2 MB se renombra a `simdash.1.log` y empieza otro; se guardan dos antiguos. En `simdash.json`:

```json
"log": { "activo": true, "nivel": "info", "maxMB": 2, "antiguos": 2 }
```

- `"activo"`: `false` no escribe nada.
- `"nivel"`: `"error"`, `"aviso"` (avisos y errores), `"info"` (por defecto) o `"detalle"` (más detalle, para cuando persigues un problema).
- `"maxMB"`, `"antiguos"`: tamaño antes de rotar y cuántos logs antiguos se guardan.

## Problemas típicos

- **El móvil no carga la página**: misma Wi-Fi que el PC (no la de invitados: muchos routers aíslan a los invitados), red del PC como *privada*, regla de firewall (`simdash --firewall`). Prueba primero en el navegador del PC con `http://localhost:8080`.
- **La página carga pero pone «Esperando al juego» (o «Esperando a Assetto Corsa» con `"juego": "ac"`)**: todavía no hay sesión en marcha. Se conecta solo al entrar en pista.
- **Forza: la página se queda en «Esperando al juego»**: Data Out apagado, o en el juego otra IP/puerto que en `simdash.json` (`127.0.0.1`, `5301`); Forza solo manda mientras conduces. Si la consola nunca dice `Forza: llega Data Out…` y tienes la versión de Microsoft Store, mira la excepción de loopback en [Forza Horizon](#firewall-y-versión-de-microsoft-store). Si dice `no puedo escuchar en …`, otro programa usa ese puerto: cámbialo en los dos sitios.
- **Los botones vibran pero no pasa nada en el juego**: AC no está en primer plano; o la tecla de esa acción en CM no es la de `simdash.json`; o AC va como administrador y simdash no.
- **¿Qué ha hecho un botón?** Mira `simdash-datos/simdash.log` ([Log](#log)): cada pulsación tiene una línea con la acción y su tecla, y otra con la ventana que la recibió (`⌨  M → ForzaHorizon6`). Si esa ventana no es el juego, el juego no tenía el foco.
- **Botón que avisa «no tiene tecla»**: esa acción tiene `"teclas": ""` en `simdash.json`.
- **Testigos de luces apagados**: falta la app de CSP o no está cargando (mira su ventana en el juego).
- **La pantalla del móvil se apaga**: toca la pantalla una vez al abrirla (Chrome necesita un toque para activar el modo «siempre encendida»); con HTTPS va mejor.
- **La pantalla OBS dice «OBS no está abierto»** con OBS abierto: falta *Habilitar servidor WebSocket* en OBS (*Herramientas → Ajustes del servidor WebSocket*) o el puerto no es el de `simdash.json`.
- **«OBS pide contraseña» / «Contraseña incorrecta»**: copia la de *Mostrar información de conexión* en `simdash.json` → `"obs"` → `"password"` y reinicia simdash.
- **Clip OBS dice que el replay buffer no está activado**: actívalo en *Ajustes → Salida* (ver [En OBS](#en-obs-una-vez)); en modo Simple, cambia la calidad de grabación de «Igual que la transmisión».
- **El retrovisor sale negro o no se mueve**: AC en «ventana sin bordes»; comprueba que el retrovisor virtual está encendido (F11) y que la zona guardada lo cubre (Ajustar zona).
- **El tema no es el de mi coche**: en el móvil, el selector de temas dice por qué ha elegido ese. Si pone «deducida del id» y la consola avisó «No encuentro la carpeta de Assetto Corsa», pon `"carpetaAC"` en `simdash.json` para que lea el `ui_car.json`. Para un coche concreto, elige el tema y **Fijar para este coche**.

## Primera prueba (lista)

Lo que no se ha podido probar sin Windows, en el orden en que conviene hacerlo:

1. Abrir `simdash.exe`, aceptar el firewall en **redes privadas**, abrir el QR en el móvil: sale «Esperando al juego» («Esperando a Assetto Corsa» con `"juego": "ac"`).
2. Entrar en pista: velocidad, marcha, RPM, luces de cambio, neumáticos y combustible se mueven con el coche. Comprobar que las presiones/temperaturas cuadran con las de las apps de AC.
3. En la consola de simdash: «App SimDash de CSP detectada». En el juego, la ventana SimDash dice «Enviando». Encender luces, largas, intermitentes, warning y limpias en el coche y ver los testigos en el móvil (también **online en No Hesi**).
4. Botonera con AC en primer plano: luces, largas, intermitentes, warning, limpias, claxon (mantener), cámara, retrovisor virtual, TC/ABS. La consola enseña `⌨ tecla → acs` en cada pulsación.
5. Asignar en Content Manager **F13** (ráfagas), **F14** (limitador de CSP) y **F15** (mirar atrás) con el truco del móvil, y probarlos.
6. Música con Spotify o YouTube sonando: título, carátula, play/pausa, siguiente, volumen.
7. Retrovisor: Ajustar zona sobre el retrovisor virtual, guardar, y mirar si el retraso es aceptable conduciendo.
8. Temas: con el Civic Type R, un BMW M, un Audi RS, el Evo y el Supra, la consola dice «Tema: … (coche). … según ui_car.json» al entrar en pista y el móvil cambia solo. Probar también un mod con nombre raro, fijar un tema desde el selector de temas y ver que se recuerda al volver con ese coche.
9. OBS: con el servidor WebSocket encendido y la contraseña en `simdash.json`, la consola dice «OBS conectado». En el móvil (pantalla OBS): Grabar/Parar (tiempo arriba), cambiar de escena, Micro, apagar el replay buffer y tocar Clip OBS (sale «Activar replay buffer»), encenderlo y guardar un clip. Cerrar OBS y volver a abrirlo: se reconecta solo.
10. Opcional: certificado HTTPS e instalar como app; mando virtual con ViGEmBus.

## Para desarrollar (sin Windows)

¿Quieres contribuir? Empieza por [CONTRIBUTING.es.md](CONTRIBUTING.es.md).

Requiere el SDK de .NET 10 (en Windows también vale; si lo instalaste con `dotnet-install` en tu usuario, pon `DOTNET_ROOT` apuntando ahí).

**Recarga en vivo (`--dev`)**: sirve la web desde la carpeta del repositorio (`src/SimDash/web`), la vigila y, al guardar un fichero, avisa a los móviles conectados por el mismo WebSocket: el CSS se cambia sin recargar y lo demás recarga la página. Solo existe con `--dev`; sin él (como en el exe normal) la web va embebida y no se vigila nada. Con `--puerto 8080` el móvil sigue usando la misma dirección de siempre (cierra antes el simdash.exe instalado).

```sh
# Desarrollo de la web con el móvil al lado: demo + recarga en vivo
dotnet run --project src/SimDash -f net10.0 -- --demo --dev

# Modo demo: telemetría inventada (un coche dando vueltas, con cambios, frenadas, intermitentes…)
# Los botones del móvil cambian el estado de la demo y se ven en consola en vez de pulsar teclas.
# Coches de la demo: Supra MKIV, Civic Type R, M3 E46, RS 3 y Lancer Evo IX. Se cambian desde el botón de tema →
# «Siguiente coche (demo)», o solos cada N segundos con --demo-rotar N.
# --web con ruta absoluta: «dotnet run» arranca el programa dentro de src/SimDash.
dotnet run --project src/SimDash -f net10.0 -- --demo --puerto 18080 --web "$PWD/src/SimDash/web"
dotnet run --project src/SimDash -f net10.0 -- --demo-rotar 20 --puerto 18080
# Demo de Forza: el mismo coche, pasado por el lector de Data Out de Forza (sin testigos, gasolina en %, clase/PI/freno de mano)
dotnet run --project src/SimDash -f net10.0 -- --demo-forza --puerto 18080
# Un volcado real de Forza reproducido en bucle (los hace simdash --volcar-forza; el de los tests va en recta)
dotnet run --project src/SimDash -f net10.0 -- --reproducir-forza "$PWD/tests/SimDash.Tests/Fixtures/fh6-gamepass-324.bin" --puerto 18081

# Tests: estructuras de memoria compartida contra volcados hechos a mano, teclas y scancodes, acciones, delta, consumo, config,
# detección de marca/coche con ids de Kunos y de mods, prioridad de temas y temas fijados, idiomas y campos nuevos de los temas,
# paquetes Data Out de Forza hechos a mano (324/331/311/232 bytes y longitudes desconocidas), todos los campos contra una
# captura real de FH6, el volcado y el reenvío, UDP local y la elección AC/Forza
dotnet test
# Tests de la web con Node: idiomas, layouts de la botonera y la lógica de la pantalla Drift (zonas, contravolante, trompo, latigazos, mejores)
cd tools && npm test

# Capturas en Chromium (sin GPU; en Windows usa Edge, o CHROMIUM=ruta) en tamaño de móvil horizontal, contra la demo:
# todas las pantallas en inglés, una en español/alemán/francés (docs/capturas/idiomas), la página del QR y cada tema.
# SHOTS=drift con DRIFT=http://localhost:18081 (un simdash --demo-forza o --reproducir-forza): docs/capturas/drift
cd tools && npm install && node capturas.mjs http://localhost:18080

# El exe para Windows (desde Linux)
dotnet publish src/SimDash -f net10.0-windows10.0.22621.0 -r win-x64 -c Release -o artifacts/win-x64
```

Estructura:

- `src/SimDash/Telemetry/AcStructs.cs` — estructuras oficiales de la memoria compartida de AC (pack 4, `wchar_t` de 2 bytes) y la de la app de CSP.
- `src/SimDash/Telemetry/` — lectura de AC, demo (con sus cinco coches), delta y consumo, y el bucle que manda la telemetría.
- `src/SimDash/Themes/` — temas: catálogo, detección de marca/coche, lectura de `ui_car.json` y el servicio que elige y guarda los fijados.
- `src/SimDash/temas/` — los temas incluidos, un JSON por tema (van embebidos en el exe).
- `src/SimDash/Input/` — combinaciones de teclas, tabla de scancodes, `SendInput`, mando virtual y cola de acciones.
- `src/SimDash/Web/` — WebSocket, ficheros de la web, certificados, IPs y QR.
- `src/SimDash/Music/` — «lo que suena» de Windows (y una lista de mentira para la demo).
- `src/SimDash/Obs/` — OBS: cliente de obs-websocket 5 (contraseña, reconexión, eventos), el servicio que manda su estado al móvil y uno de mentira para la demo.
- `src/SimDash/Mirror/` — retrovisor: captura de pantalla con Windows Graphics Capture, JPEG y su WebSocket (y uno de mentira en SVG para la demo).
- `src/SimDash/web/` — la web del móvil (HTML/CSS/JS sin compilar, va embebida en el exe); `i18n.js` y `lang/` son los idiomas.
- `csp/SimDash/` — la app Lua de CSP (también va embebida en el exe).
- `tests/SimDash.Tests/` — tests.

## Licencia

simdash se publica con la [licencia MIT](LICENSE). Copyright (c) 2026 cybercyriac.

Las tipografías incluidas van con la SIL Open Font License 1.1 y las librerías con sus propias licencias MIT: mira [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Para avisar de un fallo de seguridad, mira [SECURITY.md](SECURITY.md).
