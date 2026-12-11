# simdash

Dashboard y botonera de **Assetto Corsa** en el móvil. Un programa en el PC (`simdash.exe`) lee la telemetría de AC, sirve una web en tu red de casa, pulsa teclas cuando tocas los botones del móvil y te deja manejar la música del PC.

| Conducción | Botonera |
|---|---|
| ![Conducción](docs/capturas/1-conduccion.png) | ![Botonera](docs/capturas/2-botonera.png) |
| **Testigos encendidos** (warning, limpias, ABS actuando) | **Música** |
| ![Testigos](docs/capturas/3-testigos.png) | ![Música](docs/capturas/4-musica.png) |
| **Retrovisor** (demo) | **Ajustar la zona del retrovisor** |
| ![Retrovisor](docs/capturas/5-retrovisor.png) | ![Ajustar zona](docs/capturas/6-ajustar-zona.png) |

Hecho para **AC clásico + Content Manager + Custom Shaders Patch (CSP)**, pensando en servidores **No Hesi** (tráfico, autopista, coches de calle con luces, intermitentes y limpias). Funciona igual en cualquier sesión, online u offline.

---

## Qué necesitas

- PC con **Windows 10/11** y Assetto Corsa con Content Manager y CSP.
- Móvil **Android con Chrome**, conectado a la **misma Wi-Fi/red** que el PC.
- Nada más: `simdash.exe` lleva todo dentro (no hay que instalar .NET).

## Puesta en marcha

1. **Descarga** `simdash.exe` (de la carpeta compartida `simdash`) y déjalo en una carpeta tuya, por ejemplo `C:\simdash\`. A su lado creará `simdash.json` (teclas y opciones) y `simdash-datos\` (su certificado HTTPS).
2. **Ábrelo** con doble clic. Como el exe no está firmado, Windows SmartScreen puede decir «Windows protegió su PC»: *Más información → Ejecutar de todas formas*.
3. **Firewall**: la primera vez, Windows pregunta si deja a simdash usar la red. Marca **solo «Redes privadas»** y acepta.
   - Si no te lo preguntó o el móvil no conecta, abre una consola en la carpeta y ejecuta `simdash --firewall`. Pide permiso de administrador y crea **una** regla: *entrada, TCP, puertos 8080 y 8443, solo perfil privado, solo para este simdash.exe*. No abre nada en redes públicas ni para otros programas. Para quitarla: `netsh advfirewall firewall delete rule name="simdash"`.
   - La red del PC tiene que estar como **privada**: *Configuración → Red e Internet → (tu Wi-Fi o Ethernet) → Propiedades → Tipo de perfil de red: Privada*.
4. **Escanea el QR** que sale en la consola con la cámara del móvil (o escribe la dirección `http://192.168.x.x:8080/`). En el PC tienes el QR en grande en `http://localhost:8080/qr`.
5. **Ponlo en horizontal** y toca la pantalla una vez: se pone a pantalla completa y deja de apagarse.
6. **Añádelo a la pantalla de inicio**: menú ⋮ de Chrome → *Añadir a pantalla de inicio*. Mira [Instalarla como app](#instalarla-como-app-de-verdad) para que se abra sin barra del navegador.
7. **Arranca una sesión** en Content Manager. El móvil se enciende solo.

La consola de simdash va contando lo que pasa: AC conectado, coche y pista, móviles conectados, app de CSP detectada…

> **Importante:** las teclas van a la **ventana activa**. AC tiene que estar en primer plano (que es lo normal mientras conduces). Si haces clic en la consola de simdash o en otra ventana, los botones pulsarán allí.

## La app de CSP (testigos de luces e intermitentes)

La memoria compartida de AC (la que usan SimHub, CrewChief…) no dice nada de luces, largas, intermitentes, warning ni limpias. Eso solo lo sabe CSP. Por eso simdash trae una mini‑app de CSP, **SimDash**, que lee el estado de tu coche y se lo pasa a simdash.exe:

- Al arrancar, simdash la **copia sola** a `assettocorsa\apps\lua\SimDash` si encuentra AC en Steam (o en `"carpetaAC"` de `simdash.json`). Si no lo encuentra, la deja en `app-csp\SimDash` junto al exe para que la copies tú a `assettocorsa\apps\lua\`.
- **No hace falta abrirla**: se carga sola con AC. Si quieres comprobarla, en el juego, barra de apps de CSP → *SimDash*: enseña «Enviando a simdash» y qué luces ve.
- Si no la ves en la barra, revisa que las apps Lua de CSP estén activas (Content Manager → Ajustes → Custom Shaders Patch → GUI).
- Sin ella todo lo demás funciona; solo se quedan apagados los testigos de luces/intermitentes/limpias, y en Ajustes (⚙) del móvil lo pone.

## Las pantallas

Se cambia de pantalla **deslizando** a los lados (o tocando los puntitos de abajo).

### Conducción

- **Luces de cambio** arriba: verdes, ámbar y rojas según suben las RPM; todas en **azul parpadeando = cambia ya**. La marcha se pone azul a la vez (y roja si estás en el corte). El punto de cambio se ajusta en `simdash.json` → `"lucesCambio"` (`"inicio"` y `"cambio"`, en fracción de las RPM máximas). Las RPM máximas salen del limitador real del coche (vía la app de CSP) o, si no, de AC.
- **Reloj central**: RPM, **marcha** y **velocidad**. A los lados, barras de **freno** (izquierda) y **gas** (derecha).
- **Neumáticos**: temperatura del núcleo (color: azul frío, verde en temperatura, ámbar/rojo pasados) y **presión** (toca el panel para cambiar entre psi y bar). Debajo, un **G‑metro**.
- **Delta** contra tu mejor vuelta, tiempo de la vuelta actual, última, mejor y número de vueltas. AC clásico no da el delta: lo calcula simdash comparando con tu mejor vuelta en el mismo punto del circuito, así que aparece tras completar **una vuelta entera desde la línea** (la de salida de boxes no cuenta). En No Hesi no hay vueltas, así que ahí verás «—»; lo útil es el combustible.
- **Combustible**: litros, barra del depósito, **consumo en L/100 km y autonomía en km** (la cifra que importa en autopista) y, si das vueltas, litros por vuelta y vueltas que te quedan.
- **Testigos** abajo: intermitentes (parpadean al ritmo del coche), cortas, largas, antinieblas/extra A, warning, limpias (con su velocidad), limitador de boxes, TC y ABS (gris = activo esperando, ámbar = actuando ahora; el número es el nivel).

### Botonera

Botones grandes con vibración al pulsar. Se iluminan con el estado real del coche (luces, largas, intermitentes, warning, limpias, limitador…). Los que pone «mantén» (claxon, ráfagas, mirar atrás) funcionan mientras tienes el dedo encima. Si deslizas empezando encima de un botón, cambia de pantalla sin pulsarlo.

Arriba, mientras estás en la botonera, sigues viendo marcha y velocidad.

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

Opciones en `simdash.json` → `"retrovisor"`: `"fps"` (30), `"calidad"` JPEG (70), `"anchoMax"` (960 px; si la zona es más ancha se reduce) y `"monitor"` (-1 = el monitor donde está AC; 0, 1… para elegir otro).

Cosas a saber:

- Necesita **Windows 10 2004** o posterior. En **Windows 10**, mientras se captura Windows dibuja un **borde amarillo** alrededor de la pantalla (lo impone Windows); en **Windows 11** simdash pide quitarlo.
- Si la imagen sale **negra**, pon AC en **ventana sin bordes** en vez de pantalla completa exclusiva (la consola avisa).
- **Retraso**: no lo he podido medir sin Windows. Por cómo funciona (captura + JPEG de unos pocos ms + Wi-Fi) debería quedar en torno a 50–150 ms; con la Wi-Fi de 5 GHz, mejor. Si va a tirones, baja `"fps"` a 20 o `"anchoMax"` a 640.
- Se descartó **WebRTC**: con una zona pequeña casi todo el retraso es la Wi-Fi, y WebRTC exigiría un codificador de vídeo y una negociación que complican mucho el exe para poca mejora. Si el JPEG se queda corto, es el siguiente paso.

### Cámara de parking (investigación, no implementada)

- AC y CSP **no publican la imagen de ninguna cámara** para programas externos. El retrovisor virtual (F11) ya es, en la práctica, una cámara trasera, y es lo que usa la pantalla Retrovisor.
- **CSP sí permite fabricar una**: desde Lua, `ac.GeometryShot` dibuja la escena desde una cámara cualquiera (posición, dirección, campo de visión) a una textura (así hacen algunos coches con pantalla de CSP su cámara de marcha atrás), y `:accessData()` trae los píxeles a la CPU. Una app de CSP podría colocar una cámara en el paragolpes trasero y pasar la imagen a simdash por memoria compartida, como ya hace con las luces.
- **El precio**: un render extra de toda la escena en cada fotograma (bajada de FPS, que en No Hesi con tráfico se nota), copiar la imagen de la GPU a la CPU desde Lua, y no sé si los servidores lo permiten online. Por eso no está hecho. Alternativa ya posible: si tu coche tiene pantalla con cámara trasera de CSP visible en la vista de cabina, apunta ahí la zona del retrovisor.

### Ajustes (⚙)

Presión en bar o psi, vibración, pantalla siempre encendida, el tema (y botón para cambiarlo), estado de la app de CSP y cómo instalar la web como app.

## Temas por coche y por marca

El dash se viste según el coche que llevas: colores, fondo, tipografía de los números, color y forma de las luces de cambio, el reloj… Se cambia **solo y en vivo** al cambiar de coche, sin recargar nada.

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

Toca el **🎨** de la barra de arriba (o *Ajustes → Tema → Cambiar*):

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

| Tema | Tipo | Estilo |
|---|---|---|
| simdash | por defecto | Cian y azul neón sobre negro, luces verde-ámbar-rojo. |
| Honda | marca | Barra de revoluciones de segmentos ámbar como un S2000 de noche, blanco y rojo. |
| **Civic Type R** | coche (Honda) | Championship White y rojo Type R, fibra de carbono, números en cursiva. Civic con «type r», «ctr», EK9, EP3, FD2, FN2, FK2, FK8, FL5. |
| BMW | marca | Luz naranja de los cuadros clásicos, agujas blancas. |
| **BMW M** | coche (BMW) | Las tres franjas M, cursiva, luces en barra azul-azul-rojo. M1–M8, 1M, CS, CSL. |
| Audi | marca | Virtual cockpit: grafito, blanco, tipografía ancha. |
| **Audi RS** | coche (Audi) | Gris Nardo, panal, barra de cambio verde-amarillo-rojo del modo RS. RS2–RS7, RS Q8, TT RS, R8. |
| Mitsubishi | marca | Negro, plata y rojo, tipografía de rally. |
| **Lancer Evolution** | coche (Mitsubishi) | Rally: tajo rojo, amarillo de faros, franja de pegatinas. Lancer, Evo IV–X, TME. |
| Toyota | marca | Estilo GR: negro, blanco y rojo. |
| **Supra MKIV** | coche (Toyota) | JDM de los 90 de noche: esfera analógica, naranja, líneas de pantalla antigua. Supra con MKIV/MK4/A80/JZA80/RZ/2JZ. |
| Nissan | marca | Azul Bayside y rojo Nismo, luces que se cierran hacia el centro. |
| Mazda | marca | Rojo Soul Red y gris máquina. |
| Subaru | marca | Azul WR y dorado, luces de segmentos. |
| Porsche | marca | Cuentavueltas analógico blanco sobre negro, rojo Guards. |
| Ferrari | marca | Esfera amarilla sobre rojo Corsa, luces verde-rojo-azul de volante de F1. |
| Mercedes-AMG | marca | Plata, negro y verde petróleo. |
| Ford | marca | Azul con dos franjas blancas por el centro, tipografía condensada americana. |
| Lamborghini | marca | Giallo sobre negro, cortes en ángulo, luces hexagonales que avisan en verde. |

Ningún tema usa logos: como mucho el nombre en texto (el distintivo de arriba: «TYPE R», «M», «RS», «EVO», «SUPRA»…). Las tipografías son libres (SIL OFL) y van dentro del exe.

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
- `"luces"`: `"zonas"` de color de fuera a dentro (como mucho 30 luces), `"cambio"` (el color al parpadear «¡cambia!»), `"forma"` (`pastilla`, `punto`, `hexagono`, `segmento`, `barra`) y `"orden"` (`izquierda` o `centro`; con `centro` las zonas son media tira y se reflejan).
- `"variables"`: variables CSS de la web; lo que no pongas se queda como en el tema por defecto. Las que hay (con su valor por defecto) están al principio de [src/SimDash/web/app.css](src/SimDash/web/app.css): fondo (`--app-bg`, `--bg`, `--stripe`), paneles (`--panel`, `--panel-pattern`, `--panel-radius`, `--line`), textos (`--text`, `--dim`), acentos (`--accent`, `--accent2`, `--hot`), reloj (`--rpm1..3`, `--arc-width`, `--arc-cap`, `--redline`, `--tick…`, `--gauge-face`), marcha (`--gear`, `--gear-glow`, `--gear-font`, `--gear-style`, `--gear-skew`), números (`--num`, `--num-weight`, `--num-scale`), luces apagadas (`--led-off`), botones (`--btn-…`) y distintivo (`--badge-…`). Tipografías incluidas: Orbitron, Rajdhani, Saira Condensed, Michroma, Chakra Petch, Titillium Web, Exo 2 (normal y cursiva), Barlow Condensed, Oswald, Oxanium y Russo One.

Los colores de aviso (testigos, temperatura de neumáticos, delta) no cambian con el tema: verde es bien, ámbar atención y rojo peligro en todos.

## Las teclas: `simdash.json`

Cada botón es una acción con una combinación de teclas. simdash las pulsa con `SendInput` usando **scancodes** (como un teclado de verdad: lo ven tanto DirectInput como el resto de Windows), respetando tu distribución de teclado.

Por defecto vienen las teclas **de fábrica de AC y de CSP**. Las acciones que no tienen tecla de fábrica usan **F13, F14, F15…**: son teclas que existen para Windows pero no en ningún teclado normal, así que nunca chocan con nada. Solo hay que asignarlas una vez en Content Manager (siguiente apartado).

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
| Guardar clip | `guardar_clip` | `Ctrl+Shift+S` | CSP · Guarda la repetición de los últimos 30 s |

Cada acción en `simdash.json` es así:

```json
{ "id": "rafagas", "nombre": "Ráfagas", "teclas": "F13", "modo": "mantener", "nota": "AC · Flash headlights: asígnale F13 en Content Manager" }
```

- `teclas`: como las escribe CSP. Modificadores `Ctrl`, `Shift`, `Alt` unidos con `+`. Teclas: letras, `D0`–`D9` (fila de números), `F1`–`F24`, `Left` `Right` `Up` `Down`, `NumPad0`–`NumPad9`, `Add` `Subtract` `Multiply` `Divide`, `Home` `End` `PageUp` `PageDown` `Insert` `Delete`, `Space` `Enter` `Tab` `Escape`, `Oemtilde` y demás `Oem…`. Vacío = sin tecla (el móvil avisa).
- `modo`: `"pulsar"` (un toque) o `"mantener"` (mientras tengas el dedo).
- `visible`: `false` para quitar el botón sin borrar la acción.
- `boton`: botón del mando virtual (ver más abajo).
- Puedes **añadir acciones**: copia una, cámbiale el `id` y la tecla (p. ej. `"extra_b"` con `"Alt+NumPad8"` para Extra option B de CSP). El orden de la lista es el orden de la botonera.

Otras opciones: `"puerto"` (8080), `"https"` y `"puertoHttps"` (8443), `"frecuenciaHz"` (envíos por segundo al móvil, 30), `"pulsacionMs"` (cuánto se mantiene una tecla al tocar, 70 ms: AC lee el teclado una vez por fotograma y menos puede perderse), `"mantenerMaxMs"` (seguro: un claxon «atascado» se suelta solo a los 8 s), `"instalarAppCsp"` y `"carpetaAC"`.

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

## Problemas típicos

- **El móvil no carga la página**: misma Wi-Fi que el PC (no la de invitados: muchos routers aíslan a los invitados), red del PC como *privada*, regla de firewall (`simdash --firewall`). Prueba primero en el navegador del PC con `http://localhost:8080`.
- **La página carga pero pone «Esperando a Assetto Corsa…»**: todavía no hay sesión en marcha. Se conecta solo al entrar en pista.
- **Los botones vibran pero no pasa nada en el juego**: AC no está en primer plano; o la tecla de esa acción en CM no es la de `simdash.json`; o AC va como administrador y simdash no.
- **Botón que avisa «no tiene tecla»**: esa acción tiene `"teclas": ""` en `simdash.json`.
- **Testigos de luces apagados**: falta la app de CSP o no está cargando (mira su ventana en el juego).
- **La pantalla del móvil se apaga**: toca la pantalla una vez al abrirla (Chrome necesita un toque para activar el modo «siempre encendida»); con HTTPS va mejor.
- **El retrovisor sale negro o no se mueve**: AC en «ventana sin bordes»; comprueba que el retrovisor virtual está encendido (F11) y que la zona guardada lo cubre (Ajustar zona).
- **El tema no es el de mi coche**: en el móvil, 🎨 dice por qué ha elegido ese. Si pone «deducida del id» y la consola avisó «No encuentro la carpeta de Assetto Corsa», pon `"carpetaAC"` en `simdash.json` para que lea el `ui_car.json`. Para un coche concreto, elige el tema y **Fijar para este coche**.

## Primera prueba (lista)

Lo que no se ha podido probar sin Windows, en el orden en que conviene hacerlo:

1. Abrir `simdash.exe`, aceptar el firewall en **redes privadas**, abrir el QR en el móvil: sale «Esperando a Assetto Corsa…».
2. Entrar en pista: velocidad, marcha, RPM, luces de cambio, neumáticos y combustible se mueven con el coche. Comprobar que las presiones/temperaturas cuadran con las de las apps de AC.
3. En la consola de simdash: «App SimDash de CSP detectada». En el juego, la ventana SimDash dice «Enviando». Encender luces, largas, intermitentes, warning y limpias en el coche y ver los testigos en el móvil (también **online en No Hesi**).
4. Botonera con AC en primer plano: luces, largas, intermitentes, warning, limpias, claxon (mantener), cámara, retrovisor virtual, TC/ABS. La consola enseña `⌨ tecla → acs` en cada pulsación.
5. Asignar en Content Manager **F13** (ráfagas), **F14** (limitador de CSP) y **F15** (mirar atrás) con el truco del móvil, y probarlos.
6. Música con Spotify o YouTube sonando: título, carátula, play/pausa, siguiente, volumen.
7. Retrovisor: Ajustar zona sobre el retrovisor virtual, guardar, y mirar si el retraso es aceptable conduciendo.
8. Temas: con el Civic Type R, un BMW M, un Audi RS, el Evo y el Supra, la consola dice «Tema: … (coche). … según ui_car.json» al entrar en pista y el móvil cambia solo. Probar también un mod con nombre raro, fijar un tema desde 🎨 y ver que se recuerda al volver con ese coche.
9. Opcional: certificado HTTPS e instalar como app; mando virtual con ViGEmBus.

## Para desarrollar (sin Windows)

Requiere el SDK de .NET 10.

```sh
# Modo demo: telemetría inventada (un coche dando vueltas, con cambios, frenadas, intermitentes…)
# Los botones del móvil cambian el estado de la demo y se ven en consola en vez de pulsar teclas.
# Coches de la demo: Supra MKIV, Civic Type R, M3 E46, RS 3 y Lancer Evo IX. Se cambian desde 🎨 →
# «Siguiente coche (demo)», o solos cada N segundos con --demo-rotar N.
# --web con ruta absoluta: «dotnet run» arranca el programa dentro de src/SimDash.
dotnet run --project src/SimDash -f net10.0 -- --demo --puerto 18080 --web "$PWD/src/SimDash/web"
dotnet run --project src/SimDash -f net10.0 -- --demo-rotar 20 --puerto 18080

# Tests: estructuras de memoria compartida contra volcados hechos a mano, teclas y scancodes, acciones, delta, consumo, config,
# detección de marca/coche con ids de Kunos y de mods, prioridad de temas y temas fijados
dotnet test

# Capturas en Chromium (sin GPU) en tamaño de móvil horizontal, contra la demo (también de cada tema)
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
- `src/SimDash/Mirror/` — retrovisor: captura de pantalla con Windows Graphics Capture, JPEG y su WebSocket (y uno de mentira en SVG para la demo).
- `src/SimDash/web/` — la web del móvil (HTML/CSS/JS sin compilar, va embebida en el exe).
- `csp/SimDash/` — la app Lua de CSP (también va embebida en el exe).
- `tests/SimDash.Tests/` — tests.
