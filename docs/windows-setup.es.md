# Instalación en Windows, paso a paso

[English](windows-setup.md) | **Español**

Esta guía da por hecho que nunca has hecho nada de esto. La primera vez lleva unos 15 minutos. Necesitas:

- Un PC con **Windows 10 u 11**, **Assetto Corsa**, **Content Manager** y **Custom Shaders Patch (CSP)**. O **Forza Horizon** (paso 12): entonces los pasos de CSP y Content Manager no hacen falta.
- Un móvil (**Android con Chrome** es lo que mejor va; un **iPhone con Safari** también funciona, mira las notas de cada paso).
- El móvil y el PC en la **misma red de casa** (el mismo router).

Si algo falla, salta a [Problemas típicos](#13-problemas-típicos).

---

## 1. Descargar simdash y comprobarlo

1. Abre <https://github.com/cybercyriac/simdash/releases/latest>.
2. En **Assets**, pulsa `simdash.exe` para descargarlo.
3. Crea una carpeta solo para él, por ejemplo `C:\simdash\`, y mueve ahí `simdash.exe`. No lo abras desde *Descargas*: junto al exe crea `simdash.json` (teclas y opciones) y la carpeta `simdash-datos\` (su certificado HTTPS), y te interesa encontrarlos.
4. **Comprueba que el fichero es el bueno** (opcional, recomendado). Las notas de la versión llevan el **SHA-256** del exe. En la carpeta, pulsa en la barra de direcciones, escribe `powershell` y pulsa Intro. En la ventana azul escribe:

   ```powershell
   Get-FileHash .\simdash.exe
   ```

   El `Hash` largo que sale tiene que ser exactamente el de las notas de la versión (mayúsculas o minúsculas da igual). Si no coincide, bórralo y descárgalo otra vez; si sigue sin coincidir, no lo abras y [abre un issue](https://github.com/cybercyriac/simdash/issues).

## 2. Primer arranque: SmartScreen

Haz doble clic en `simdash.exe`. Se abre una consola negra: eso es simdash. Déjala abierta mientras juegas (puedes minimizarla).

El exe no está firmado con un certificado de pago, así que Windows puede enseñar un cuadro azul **«Windows protegió su PC»**. Pulsa **Más información → Ejecutar de todas formas**. Solo lo pregunta una vez por versión.

Si el antivirus se queja: simdash pulsa teclas y lee la memoria de AC, como SimHub o un programa de macros. Puedes comprobar el hash (paso 1) o compilarlo tú desde el código (mira el [README](../README.es.md)).

## 3. Firewall: solo red privada

El móvil se conecta al PC, así que Windows tiene que dejar que simdash reciba conexiones, pero **solo en tu red de casa**.

1. La primera vez Windows pregunta *«¿Permitir que simdash se comunique en estas redes?»*. Marca solo **Redes privadas**, desmarca **Redes públicas** y pulsa **Permitir**.
2. Si no lo preguntó, o luego el móvil no conecta: en la carpeta de simdash abre PowerShell (como en el paso 1) y ejecuta:

   ```powershell
   .\simdash.exe --firewall
   ```

   Pide permisos de administrador y crea una sola regla: entrada, TCP puertos 8080 y 8443, solo redes privadas, solo para este `simdash.exe`. Para quitarla: `netsh advfirewall firewall delete rule name="simdash"`.

### Poner el Wi-Fi (o el cable) como red privada

La regla solo sirve si Windows trata tu red de casa como **privada**. Para comprobarlo:

- **Windows 11**: *Configuración → Red e Internet → Wi-Fi* (o *Ethernet*) → pulsa en el nombre de tu red (o *Propiedades*) → **Tipo de perfil de red: Red privada**.
- **Windows 10**: *Configuración → Red e Internet → Estado → Propiedades* (debajo de tu red) → **Perfil de red: Privado**.

Hazlo solo con tu red de casa. Las de la cafetería, el hotel y demás déjalas como *Pública*: ahí simdash no será accesible, que es lo que quieres.

## 4. La misma red en el móvil y el PC

- El móvil tiene que estar en el **Wi-Fi del mismo router** al que está conectado el PC (por cable o Wi-Fi).
- No en el Wi-Fi de **invitados**: casi todos los routers aíslan a los invitados del resto de la red.
- Quita la **VPN** del móvil mientras usas simdash, o intentará llegar al PC por internet.
- Algunos routers tienen activado el **«aislamiento de AP» / «aislamiento de clientes»** en el Wi-Fi. Si nada funciona, búscalo en la configuración del router y desactívalo en tu red principal.

## 5. La IP del PC

Al arrancar, la consola de simdash enseña la dirección que hay que abrir en el móvil:

```text
  Abre en el móvil: http://192.168.1.50:8080/
```

Tus números serán otros; suelen empezar por `192.168.` o `10.`. Si la consola también lista *Otras IPs de este PC* y la primera no funciona, prueba esas.

Para verla tú: abre PowerShell y ejecuta `ipconfig`. Busca **Dirección IPv4** en el adaptador de Wi-Fi o Ethernet.

Consejo: la IP puede cambiar cuando se reinicia el router. En la configuración del router, dale al PC una dirección fija (*reserva DHCP*) y el acceso directo del móvil seguirá funcionando.

## 6. Conectar el móvil (código QR)

1. Apunta con la cámara del móvil al **QR** de la consola de simdash y abre el enlace. En el PC también hay un QR grande en `http://localhost:8080/qr` (ábrelo en el navegador del PC).
2. O escribe en el navegador del móvil la dirección del paso 5, por ejemplo `http://192.168.1.50:8080/`.
3. Pon el móvil **en horizontal** y toca la pantalla una vez: pasa a pantalla completa y deja de apagarse.
4. Si pone **«Esperando al juego»** (o «Esperando a Assetto Corsa»), la conexión funciona. Se despierta solo cuando sales a pista.

Antes de seguir puedes probar en el PC: abre `http://localhost:8080` en el navegador del PC. Si ahí funciona y en el móvil no, el problema es el firewall o la red (pasos 3 y 4).

## 7. Certificado HTTPS (opcional, recomendado)

Con `http://` funciona todo, pero el navegador deja su barra a la vista y no puede instalar la página como app de verdad. Con el certificado propio de simdash tienes `https://`, icono de app y un «no apagar la pantalla» más fiable. El certificado se crea en tu PC la primera vez y solo vale para el simdash de tu PC.

### Android (Chrome)

1. En el móvil abre `http://IP-DEL-PC:8080/certificado` (o Ajustes ⚙ en el móvil → enlace del certificado). Se descarga `simdash-ca.crt`.
2. *Ajustes → Seguridad y privacidad → Más ajustes de seguridad → Cifrado y credenciales → Instalar un certificado → **Certificado de CA*** → elige `simdash-ca.crt`. Los nombres cambian según la marca: busca «certificado» en Ajustes. Android avisa de que una CA puede ver tu tráfico; esta solo la usa simdash, y su clave no sale nunca de la carpeta `simdash-datos\` de tu PC.
3. Abre `https://IP-DEL-PC:8443/` (lo enseña la consola) → menú ⋮ de Chrome → **Instalar aplicación** (o *Añadir a pantalla de inicio*).

### iPhone (Safari)

1. Abre `http://IP-DEL-PC:8080/certificado` **en Safari** (no en Chrome). Pulsa **Permitir**: *«Perfil descargado»*.
2. *Ajustes → General → VPN y gestión de dispositivos* → el perfil **simdash CA** → **Instalar** (pide el código del iPhone).
3. *Ajustes → General → Información → **Ajustes de confianza de certificados*** → activa **simdash CA**. Sin este paso Safari sigue diciendo que la página no es segura.
4. Abre `https://IP-DEL-PC:8443/` en Safari → botón Compartir → **Añadir a pantalla de inicio**.

En iPhone los botones no vibran y Safari no deja poner las páginas web a pantalla completa (iOS no permite ninguna de las dos cosas); abierta desde el icono de la pantalla de inicio, la página ocupa la pantalla igualmente. simdash se prueba sobre todo en Android.

**No compartas `simdash-datos\`.** Ahí está la clave privada del certificado. No envíes esa carpeta ni la subas a ningún sitio. Si crees que se ha filtrado, borra la carpeta, vuelve a abrir simdash (crea una nueva) e instala el `simdash-ca.crt` nuevo en el móvil, quitando el viejo.

**Emparejar el móvil.** La primera vez el móvil solo puede ver: los botones, la música, OBS y el retrovisor piden emparejarlo. Toca **Emparejar** en el móvil y teclea el código de 6 cifras que sale en la consola de simdash. La lista de móviles emparejados también está en `simdash-datos\` (`dispositivos.json`, solo hashes de sus claves); `simdash --dispositivos` la enseña y `simdash --olvidar <id>` olvida uno. Detalles en el README, *Emparejamiento y seguridad*.

## 8. CSP y la app Lua SimDash

AC no cuenta a otros programas si llevas las luces, los intermitentes o los limpias encendidos; CSP sí. simdash trae una app de CSP diminuta, **SimDash**, que solo lee el estado de tu coche y se lo pasa.

1. **CSP tiene que estar instalado**: Content Manager → *Ajustes → Custom Shaders Patch*. Si esa página ofrece instalarlo, hazlo.
2. **Las apps Lua tienen que estar permitidas**: Content Manager → *Ajustes → Custom Shaders Patch → GUI* (en algunas versiones *General*) → comprueba que las apps Lua están activadas.
3. **La app se instala sola**: al arrancar, simdash la copia a `assettocorsa\apps\lua\SimDash` si encuentra AC en Steam. La consola lo dice. Si AC está en otra carpeta, cierra simdash, abre `simdash.json` con el Bloc de notas y pon, por ejemplo, `"carpetaAC": "D:\\Juegos\\steamapps\\common\\assettocorsa"` (con las barras dobles), guarda y vuelve a abrir simdash. Si aun así no lo encuentra, deja la app en `app-csp\SimDash` junto al exe: copia esa carpeta `SimDash` dentro de `assettocorsa\apps\lua\` a mano.
4. **Compruébalo en el juego**: abre la barra de apps de CSP (lleva el ratón al borde derecho de la pantalla) → *SimDash*. Tiene que poner «Enviando a simdash» con un contador que sube. No hace falta dejar su ventana abierta. La consola de simdash también avisa cuando detecta la app.

Sin la app funciona todo lo demás; solo se quedan apagados los testigos de luces, intermitentes y limpias.

## 9. Asignar F13, F14 y F15 en Content Manager (también con volante)

Casi todos los botones usan las teclas de fábrica de AC y CSP (luces `L`, claxon `H`, intermitentes `Alt+←/→`, warning `Alt+↓`…). Tres acciones no tienen tecla de fábrica, así que simdash usa **F13**, **F14** y **F15**: teclas que Windows entiende pero que ningún teclado normal tiene, y por eso no chocan con nada.

| Botón del móvil | Dónde en Content Manager | Tecla |
|---|---|---|
| Ráfagas | *Ajustes → Assetto Corsa → Controles*, botones del coche: **Flash headlights** | `F13` |
| Limitador de boxes | *Ajustes → Assetto Corsa → Controles* → sección **Custom Shaders Patch**: **Pit limiter** | `F14` |
| Mirar atrás | *Ajustes → Assetto Corsa → Controles*, vista: **Glance back** | `F15` |

**Cómo asignarlas (el truco del móvil):**

1. Abre simdash y la página en el móvil (pantalla *Botonera*).
2. En Content Manager, ve al control (por ejemplo *Flash headlights*) y **pulsa en su casilla de teclado**: se queda esperando una tecla.
3. **Toca el botón en el móvil** (*Ráfagas*). simdash pulsa F13 en la ventana activa, que es Content Manager, y queda asignada.
4. Repite con *Pit limiter* (F14) y *Glance back* (F15). Pulsa **Guardar** si tu versión de CM tiene botón de guardar en los controles.

**Con volante:** en los controles de Content Manager, con el método de entrada *Volante*, cada acción tiene una casilla para el **botón del volante** y otra aparte para el **teclado**. Pon F13/F14/F15 en la de **teclado**; los botones del volante siguen funcionando igual. Si solo ves una casilla, busca una pestaña o columna *Teclado* en la misma página de Controles. No pises con la tecla del móvil un botón del volante que uses.

Si CM no coge F13 desde el móvil: cierra AC/CM, abre `Documentos\Assetto Corsa\cfg\controls.ini` con el Bloc de notas, busca la sección de la acción y pon `KEY=0x7C` (F13), `0x7D` (F14) o `0x7E` (F15).

**Al conducir**, las teclas van a la **ventana que está delante**. AC tiene que ser la ventana activa (normalmente lo es). Si haces clic en la consola de simdash, los botones pulsan teclas ahí.

Si abres AC o Content Manager **como administrador**, Windows bloquea las teclas de los programas normales: abre simdash también como administrador (la consola avisa cuando pasa).

## 10. OBS (opcional)

Para guardar clips, grabar y cambiar de escena desde el móvil con **OBS Studio 28 o más nuevo**:

1. En OBS: *Herramientas → Ajustes del servidor WebSocket* → marca **Activar servidor WebSocket**, puerto `4455`, deja marcada **Activar autenticación**, pulsa **Mostrar información de conexión** y copia la **contraseña**.
2. Cierra simdash. Abre `simdash.json` con el Bloc de notas y pon la contraseña en la sección `"obs"`:

   ```json
   "obs": { "activo": true, "host": "127.0.0.1", "puerto": 4455, "password": "pegala-aqui", "micro": "" }
   ```

   Guarda y abre simdash. La consola dice «OBS conectado» cuando conecta.
3. Para el **clip de OBS** (los últimos segundos en vídeo): en OBS *Ajustes → Salida* → activa el **Búfer de repetición** y ponle el tiempo máximo (30–60 s). En modo *Simple*, la calidad de grabación no puede ser «Igual que la emisión». Arranca el búfer cada vez que abras OBS (o desde el móvil).

Con OBS en el mismo PC no hace falta ninguna regla de firewall. Más detalles: [OBS en el README](../README.es.md#obs).

## 11. Arrancar simdash con Windows (opcional)

1. Pulsa **Win + R**, escribe `shell:startup` y pulsa Intro. Se abre una carpeta.
2. En otra ventana, clic derecho en `simdash.exe` → *Mostrar más opciones* (Windows 11) → **Crear acceso directo**.
3. Mueve ese acceso directo a la carpeta de inicio.

simdash abrirá su consola cada vez que inicies sesión. Para quitarlo, borra el acceso directo. Si necesitas que vaya como administrador (paso 9), usa el *Programador de tareas*: *Crear tarea → Desencadenadores: Al iniciar la sesión → Acciones: iniciar `simdash.exe`* y marca **Ejecutar con los privilegios más altos**.

## 12. Forza Horizon (opcional)

simdash también lee Forza Horizon 4/5/6 (y Forza Motorsport) con la telemetría **Data Out** del juego. No hay que elegir nada en simdash: por defecto (`"juego": "auto"` en `simdash.json`) lee Forza mientras lleguen sus datos y, si no, Assetto Corsa.

1. En el juego: *Ajustes → HUD y juego* → **Data Out**: activado, **Data Out IP Address**: `127.0.0.1`, **Data Out IP Port**: `5301`. Si el juego pide un **formato de paquete** (Forza Motorsport), elige **Dash**.
2. Abre simdash y conduce. La consola dice `Forza: llega Data Out a 127.0.0.1:5301 …` y el móvil enseña una etiqueta **FORZA** junto al coche. Forza no manda nada en menús ni en pausa: entonces el móvil dice que Forza está en un menú y mantiene la botonera de Forza (con Esc, Espacio y flechas para los menús) mientras el juego esté abierto.
3. **Firewall**: nada que hacer si el juego va en el mismo PC (el tráfico local a `127.0.0.1` no se filtra). Solo si Forza va en otro PC o en una Xbox: pon `"ip": "0.0.0.0"` en la sección `"forza"`, en el juego la IP del PC (paso 5), y permite el puerto en una consola de administrador:
   `netsh advfirewall firewall add rule name="simdash forza" dir=in action=allow protocol=UDP localport=5301 profile=private`
4. Solo **versión de Microsoft Store / Game Pass**: las apps de la Store no pueden mandar a `127.0.0.1` sin una excepción. Si la consola nunca enseña `Forza: llega Data Out…`, abre PowerShell como administrador, ejecuta `Get-AppxPackage *Forza* | Select-Object Name, PackageFamilyName` y luego `CheckNetIsolation LoopbackExempt -a -n="<ese PackageFamilyName>"`. La versión de Steam no lo necesita.

5. **Botonera**: con Forza el móvil enseña la **botonera de Forza** (`"accionesForza"` en `simdash.json`), ya con las teclas de fábrica de Forza Horizon 6 en teclado (fuente: [techwiser.com/forza-horizon-6-controls](https://techwiser.com/forza-horizon-6-controls/)). Compruébalas una vez en el juego en **Ajustes → Controles → Cambiar asignación** y, con Forza delante, toca **Mapa** en el móvil: se tiene que abrir el mapa. Si has cambiado una tecla en el juego, pon la tuya en `"teclas"`. Luces y GPS no tienen tecla de fábrica en FH6; usa los tres **Personalizado** para teclas que asignes tú.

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
| Radio siguiente / anterior | `radio_sig`, `radio_ant` | `Oemplus` (=) / `OemMinus` (-): las dos teclas a la izquierda de Retroceso, por posición | pulsar |
| Activar | `activar` | `Enter` | pulsar |
| Atrás / Pausa (menús) | `menu_esc` | `Escape` | pulsar |
| Espacio (menús) | `menu_espacio` | `Space` | pulsar |
| Arriba / Abajo / Izquierda / Derecha (menús) | `menu_arriba`, `menu_abajo`, `menu_izq`, `menu_der` | `Up`, `Down`, `Left`, `Right` | pulsar |
| Personalizado 1–3 | `personalizado_1` … `personalizado_3` | *(ninguna)* | pulsar |

   Teclas y no el mando virtual: con un volante conectado, Forza cambia de dispositivo activo (y puede cambiar el perfil de controles en mitad de la conducción) en cuanto ve un botón de mando; el teclado convive con el volante. Detalles y límites: [Botonera de Forza en el README](../README.es.md#botonera-de-forza).

Por qué `5301` y no `5300`: la documentación oficial de Forza Horizon 6 dice que se eviten los puertos 5200–5300, que el juego usa para su propio socket. Vale cualquier puerto libre si es el mismo en el juego y en `simdash.json` → `"forza"` → `"puerto"`.

**Qué tienes con Forza y qué no (frente a AC)**: velocidad, marcha, RPM, luces de cambio con las RPM máximas reales del coche, acelerador/freno, freno de mano, tiempos de vuelta, vueltas, posición, gasolina **en %**, temperatura de neumáticos y medidor de G; y además, lo que AC no enseña: el deslizamiento y el recorrido de suspensión de cada rueda (donde con AC va la presión), potencia, par y turbo (donde con AC va el delta), y dirección y embrague. No vienen en los datos de Forza: testigos de luces/intermitentes/limpias/TC/ABS/limitador (se ocultan), delta en vivo, el nombre del coche y la pista, y **la presión de los neumáticos**: Data Out no tiene ese campo, así que simdash no la enseña ni la inventa. Temas: Forza solo da un número de coche, así que sale el tema por defecto o el que elijas y **fijes** para ese coche. La botonera pasa a la de Forza (paso 5). Tabla completa y fuentes del formato: [Forza Horizon en el README](../README.es.md#forza-horizon). El formato de FH6 sale de su documentación oficial y se ha comprobado con una captura real (versión Game Pass): si la consola dice `paquete de N bytes, una longitud que simdash no conoce`, abre un issue con esa línea. Para ver qué manda tu juego campo a campo, arranca una vez `simdash --volcar-forza` y conduce unos segundos: deja en `simdash-datos` los paquetes y un resumen (`forza-muestras-….txt`).

## 13. Problemas típicos

- **Windows dice «Windows protegió su PC»**: *Más información → Ejecutar de todas formas* (paso 2).
- **El móvil no carga la página**:
  - Prueba primero `http://localhost:8080` en el navegador del PC. Si ahí tampoco va, simdash no está abierto u otro programa usa el puerto 8080 (la consola lo dice; cambia `"puerto"` en `simdash.json`).
  - El mismo router, no el Wi-Fi de invitados, sin VPN en el móvil (paso 4).
  - La red del PC es **Privada** (paso 3) y existe la regla del firewall (`simdash --firewall`).
  - Usa la IP que enseña la consola, no una vieja (paso 5).
- **La página carga pero se queda en «Esperando al juego»**: aún no hay sesión. Conecta cuando estás en pista. Con Forza: Data Out activado, la misma IP y puerto en el juego y en `simdash.json`, y tienes que estar conduciendo (paso 12).
- **La página dice «Sin conexión con el PC» tras suspender el PC o caerse el Wi-Fi**: se reconecta sola en unos segundos. Si la IP del PC ha cambiado, escanea el QR nuevo.
- **Los botones vibran pero en el juego no pasa nada**: AC no es la ventana activa; la tecla de CM no es la de `simdash.json`; o AC va como administrador y simdash no.
- **Un botón dice «sin tecla»**: esa acción tiene `"teclas": ""` en `simdash.json`.
- **Los testigos de luces/intermitentes no se encienden**: la app de CSP no está cargada (paso 8).
- **simdash se cierra al arrancar con un error de `simdash.json`**: hay una errata en el fichero. La consola dice en qué línea. Corrígela, o renombra el fichero y simdash crea uno nuevo.
- **La dirección `https://` da aviso de certificado**: el certificado no está instalado o (iPhone) no tiene la confianza activada (paso 7). La dirección `http://…:8080` siempre funciona.
- **La pantalla OBS dice «OBS no está abierto»** con OBS abierto: el servidor WebSocket está apagado en OBS o el puerto no es 4455. **«Contraseña incorrecta»**: cópiala otra vez de *Mostrar información de conexión* (paso 10).
- **El retrovisor sale negro**: pon AC en *ventana sin bordes* y activa el retrovisor virtual de AC (F11).

¿Sigues atascado? [Abre un issue](https://github.com/cybercyriac/simdash/issues/new/choose) y pega lo que dice la consola de simdash (tapa tu IP si quieres).
