# Contribuir a simdash

[English](CONTRIBUTING.md) | **Español**

¡Gracias por ayudar! Se agradecen avisos de fallos, ideas, temas, traducciones y código, en inglés o en español. Al participar aceptas el [Código de conducta](CODE_OF_CONDUCT.md) (en inglés).

**Fallos de seguridad**: no abras una issue ni una PR; sigue [SECURITY.md](SECURITY.md).

## Nada de datos personales

Las issues, las PR y los commits son públicos. Antes de publicar logs, capturas, volcados de Forza o tu `simdash.json`, quita:

- direcciones IP, nombres del PC y de la Wi-Fi, y rutas con tu usuario (`C:\Users\...`);
- contraseñas (OBS), tokens, códigos de emparejamiento y todo lo de `simdash-datos\` que no sean las líneas del log que hagan falta;
- nombres reales, correos, nombres de jugadores y chats de servidores.

En ejemplos y tests usa valores inventados, como `192.168.x.x`. Mira también el nombre y el correo que git pone en tus commits: GitHub ofrece una dirección `noreply` privada.

## Compilar

Hace falta el [SDK de .NET 10](https://dotnet.microsoft.com/download) y, para los tests de la web, [Node.js](https://nodejs.org) 22 o posterior. El juego no hace falta: el modo demo se inventa la telemetría, y también funciona en Linux y macOS.

```sh
dotnet build
# Demo con recarga en vivo de la web: http://localhost:8080
dotnet run --project src/SimDash -f net10.0 -- --demo --dev
# El exe para Windows
dotnet publish src/SimDash -f net10.0-windows10.0.22621.0 -r win-x64 -c Release -o artifacts/win-x64
```

En [Para desarrollar](README.es.md#para-desarrollar-sin-windows), en el README, están las demás opciones de la demo, las capturas y qué hay en cada carpeta.

## Tests

```sh
dotnet test
cd tools
npm ci
npm test
```

El CI pasa lo mismo en Windows en cada PR, y tiene que salir bien. La lógica nueva lleva tests. Lo que solo funciona en un Windows real o con el juego (teclas, captura de pantalla, memoria compartida) no se puede probar ahí: cuenta en la PR qué has probado a mano.

## Estilo

- Sigue el estilo del código que tengas alrededor. No hay formateador: 4 espacios en C#, 2 en JavaScript, `Nullable` activado y sin avisos nuevos del compilador.
- La web del móvil es HTML/CSS/JS a secas, sin framework ni compilación. La lógica pura va en su propio fichero, sin DOM, para probarla con Node (como `drift.js`).
- Los textos del móvil van en `src/SimDash/web/lang/`, con las mismas claves en los cuatro idiomas (lo comprueba un test). Si no hablas alguno, hazlo lo mejor que puedas y dilo en la PR.
- Los comentarios explican el porqué, no el qué. En C# casi todos están en español; en inglés también valen.
- La documentación tiene un fichero por idioma: cambia `README.md` y `README.es.md` a la vez, y lo mismo con las demás parejas.
- Evita dependencias nuevas; si hace falta una, explica por qué y añade su licencia a [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- simdash solo lee telemetría oficial y pulsa teclas. Nada que toque el proceso del juego ni que pueda molestar a un anticheat.

## Proponer una PR

1. Si es algo grande, abre antes una issue para acordar la idea antes de que le dediques tiempo.
2. Haz un fork del repo y crea una rama desde `main`.
3. Un solo tema por PR, con mensajes de commit cortos que digan qué cambia.
4. Rellena la plantilla: qué, por qué, cómo lo has probado, y capturas si cambia la interfaz.
5. Espera al CI y a la revisión. Todos los cambios llegan a `main` con una PR revisada.

Tu contribución se publica con la [licencia MIT](LICENSE) del proyecto.

## Releases (mantenedor)

Cambia `<Version>` en `src/SimDash/SimDash.csproj`, fusiona, crea el tag `vX.Y.Z` en `main` y empújalo. El [workflow de release](.github/workflows/release.yml) compila el exe, lo atesta y publica la release con su SHA-256. Si ya habías creado la release a mano, respeta tus notas pero **sustituye el exe** por el que ha compilado y actualiza el hash.
