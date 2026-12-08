# BubbleMemSharp: Bubble Memories en C#

Port de *Bubble Memories: The Story of Bubble Bobble III* (1996, Taito) a C# con raylib, derivado de MAME (Taito F3), con adaptación para 4 jugadores. Solo Windows.

Requiere tu propia copia de *Bubble Memories* (1996). Este programa no incluye los datos del juego.

**Es un port, no una emulación.** La lógica del juego está traducida a C# y corre directamente en .NET, sin emular el procesador original. Solo el audio usa emulación de chips (la CPU de sonido 68000, el ES5505 y el resto de la placa de sonido). La emulación se usa en la extracción inicial para generar los archivos de audio. Cuando todos esos archivos existen, el juego reproduce solo los archivos y la emulación no corre; si falta alguno, la emulación queda activa como respaldo. La ROM original no se vuelve a leer.

> **A los amantes de *Bubble Memories*:** este juego es una joya, quizás el mejor de la saga. Este proyecto es un homenaje de fan a fan: no viene a reemplazar al original, solo le suma algunas funciones y cuida su esencia. Todos los derechos del juego, su música, sus gráficos y su marca son de Taito. Si te gusta de verdad, apoyá el original, que es el que se lo merece.

Si te gustan los juegos de TAITO, conseguilos en:

- Steam: [Bubble Bobble 4 Friends: The Baron's Workshop](https://store.steampowered.com/app/1287030)
- Steam: [Bubble Bobble Sugar Dungeons](https://store.steampowered.com/search/?term=bubble+bobble+sugar+dungeons)
- Steam, buscar títulos de Taito: [store.steampowered.com](https://store.steampowered.com/search/?term=taito)
- GOG, buscar títulos de Taito: [gog.com](https://www.gog.com/en/games?query=taito)

## Primer inicio

1. Ejecutá el port. Si ya existe la carpeta `Files\` junto al ejecutable, se usa y no busca la ROM.
2. Si no, busca `Roms\bubblem.zip` . Si no lo encuentra, muestra la pantalla "ROM no encontrada" con "Elegir archivo" para buscar tu copia.
3. Con la ROM, el programa extrae los datos necesarios a la carpeta `Files\` junto al ejecutable. Los archivos de audio se generan al iniciar la primera vez.
4. Bug conocido: demora de 1 minuto en el primer inicio para la gestión del audio

## Juego en red (Net play)

Juego en red en LAN por UDP, con sincronización lockstep: cada jugador envía sus controles y el juego avanza cuando llegan los de todos. El retardo de entrada se configura de 0 a 4 cuadros.

**Desde el menú** (TAB, en cualquier pantalla, opción NET PLAY):

- CREATE ROOM: crea una sala y espera al otro jugador.
- JOIN ROOM: busca salas en la red local y te une a una.
- SETTINGS: PORT e INPUT DELAY.
- DISCONNECT, YOUR IP y STATUS: desconectar, ver tu IP y el estado de la conexión.

Las salas se anuncian por broadcast UDP (puerto de descubrimiento 7130). El puerto de juego es el de `NetPort` (por defecto 7000).

**Configuración** (`Bubblememories.cfg` y `Netplay.cfg`):

| Clave | Valores | Descripción |
|---|---|---|
| NetMode | OFF / HOST / JOIN | Modo de red |
| NetIP | IP | Dirección del anfitrión al unirse |
| NetPort | puerto | Puerto de juego (7000 por defecto) |
| NetDelay | 0 a 4 | Retardo de entrada |
## Controles

| Acción | Jugador 1 | Jugador 2 | Jugador 3 | Jugador 4 (numpad) |
|---|---|---|---|---|
| Izquierda | A | G | Flecha izquierda | 1 |
| Derecha | S | H | Flecha derecha | 2 |
| Disparar | F | K | Shift derecho | 6 |
| Saltar | D | J | Ctrl derecho | 5 |
| Arriba | Flecha arriba | I | - | - |
| Abajo | Flecha abajo | - | - | - |
| Inicio | F1 | F2 | F3 | F4 |
| Moneda | F5 | | | |
| Menú de opciones | Tab (en cualquier pantalla) | | | |
| Elegir en menús | Enter / Espacio | | | |

Hasta 4 jugadores (2 por defecto; 4 con `FourPlayers=T`). Se puede usar teclado o joystick (mando de Raylib: cruceta o stick izquierdo para moverse, botones configurables para saltar y disparar). Si hay varios mandos, solo responde el elegido para cada jugador. Para salir, cerrá la ventana con la X.

## Configuración (`Bubblememories.cfg`)

Se crea solo al primer inicio. Cada clave tiene su valor por defecto; los cambios desde el menú (TAB) se aplican al momento. Si editás el archivo a mano, reiniciá el juego.

| Clave | Valores | Descripción |
|---|---|---|
| WaitAMoment | T / F | Cuenta "WAIT A MOMENT" del arranque |
| BlackBackground | T / F | No dibuja el fondo de la ronda |
| SoundVolume | 0 a 100 | Volumen de los efectos |
| MusicVolume | 0 a 100 | Volumen de la música |
| LivesAtStart | 1 a 99 | Vidas iniciales |
| SuperMode | T / F | Código "SUPER MODE" del título ya puesto |
| OriginalMode | T / F | Código "ORIGINAL GAME" del título ya puesto |
| PowerUpMode | T / F | Código "POWER UP" del título ya puesto |
| FourPlayers | T / F | Unión parcial de P3 / P4 (4 jugadores) |
| PlayerReady | T / F | Leyendas "Player N Ready!" |
| FullScreen | NO / ORIGINAL / WIDESCREEN | Modo de pantalla |
| Fps | 60 a 240 | Frecuencia de dibujo (interpolación) |
| Showfps | T / F | Mostrar FPS |

## Controles (`controllers.cfg`)

Se crea solo al primer inicio, junto al ejecutable. Si no existe, rigen los valores por defecto de la tabla de controles. Se edita desde el menú de opciones (TAB, en cualquier pantalla); si lo tocás a mano, reiniciá el juego.

| Clave | Valores | Descripción |
|---|---|---|
| Pn.Device | KEYBOARD / JOYSTICK / JOY:índice:nombre | Dispositivo con el que juega el jugador n |
| Pn.Up, Down, Left, Right, Jump, Shoot | Nombre de tecla de Raylib (A, F, Up, RightShift...) o None | Teclas de mover, saltar y disparar |
| Pn.JoyJump, Pn.JoyShoot | Nombre de botón de Raylib (RightFaceDown...) o None | Botones de saltar y disparar en el mando |

Con joystick, las direcciones salen del D-pad o del stick izquierdo; solo se configuran saltar y disparar. Inicio: F1..F4; moneda: F5 / Select del mando 0 (no configurables). Una tecla no puede repetirse entre jugadores en modo teclado. Si elegís un mando y lo desconectás, se vuelve al teclado automáticamente.

## Compilar

Requiere .NET 8 SDK (Windows).

```
dotnet build
dotnet run
```

Para generar un ejecutable para distribuir, copiá la carpeta `bin\...\net8.0\` completa (el `.exe` necesita las `.dll`, `runtimeconfig.json`, `Raylib-cs.dll` y la carpeta `runtimes\` junto a él). La ROM original (`Roms\bubblem.zip`) y la carpeta `Files\` se esperan junto al ejecutable.

## Registro de errores

Si el juego se cierra por un error, se escribe `log_error.cfg` junto al ejecutable, con la excepción y el estado del juego en ese momento (pasadas, ROM, etc.).

## Créditos y fuentes

- **Bubble Memories** (Taito, 1996): diseño Harumi Kasuga, Takahiro Fujito; personajes Uoosy Marler, Akiyoshi Takada, Mari Fukusaki, Miwa Kamiya; mapas Takaaki Furukawa, Makoto Fujita; música Yasuko Yamada (Zuntata); SFX Ishikawa Babio (BABI); hardware Takeshi Kinugasa, Katsumi Kaneoka, Tomio Takeda, Kazuhiko Bando.
- **MAME** (driver `bubblem`, Bryan McPhail / Aaron Giles / Ian Schmidt / R. Belmont): referencia de hardware y ROM.
- **raylib 6.0** (vía Raylib-cs 8.1.0, zlib): ventana, gráficos y audio.
- **.NET 8** (MIT).
- Núcleo de sonido propio: CPU 68000, ES5505, ES5510 (host), DUART MC68681 y MB87078.

## Diferencias con el juego original

### Jugabilidad

- **Pausa**: no hay menú de pausa estilo arcade; el port corre el juego a 60 Hz con ventana configurable (60 a 240 fps, con interpolación de sprites y fondo).
- **Controles**: se agregan teclado (hasta 4 jugadores) y joystick, configurables en `controllers.cfg`.
- **Opciones**: menú de opciones (TAB, en cualquier pantalla) con volumen de música y efectos, vidas iniciales, modo Super/Original/Power Up, 4 jugadores, FPS, pantalla completa, etc.

### Presentación

- **Ventana**: se abre escalada (x3 por defecto). Pantalla completa opcional: ORIGINAL (aspecto original) o WIDESCREEN (continuación del marco del nivel en las barras laterales).
- **Filtros**: ninguno por defecto; el juego se dibuja fiel al original.
- **Interfaz**: adaptada para 4 jugadores (modo FourPlayers).

### Sonido y datos

- **Música y efectos**: los genera en vivo el driver de sonido nativo del port, sin archivos de audio pregenerados. El código del driver de sonido está traducido a C# y corre sin emular el procesador 68000; los chips de sonido ES5505 y ES5510 están implementados en C#. El volumen de música y efectos se controla por separado desde el menú de opciones (TAB).
- **Datos**: los `.bin` se extraen una vez a `Files\` y luego se leen solo de esa carpeta. El audio también se lee de ahí.

### Errores

- Si el juego se cierra por un error, escribe `log_error.cfg` junto al ejecutable.

## Desarrollo propio

- Versión para 4 Jugadores (no se agregaron sprites, se reciclan los Player1 y Player2, repintando)
- Port de Bubble Memories (Taito F3) a C#/.NET que usa un arreglo de memoria con las mismas direcciones del original, validado pasada por pasada contra MAME.
- Extracción automática de los datos del juego desde `bubblem.zip` a `Files\`, con ventana de progreso y búsqueda de la ROM.
- Ventana centrada, pantalla completa (original / widescreen) y escalado entero con interpolación de sprites y fondo.
- Audio: pistas pre-renderizadas desde la emulación de la placa de sonido (68000, ES5505, ES5510, DUART, MB87078), con volumen separado para música y efectos.
- Controles de teclado (hasta 4 jugadores) y joystick, configurables en `controllers.cfg`, con menú de opciones (TAB).
- Interfaz adaptada para 4 jugadores (modo FourPlayers).
- Registro de errores (`log_error.cfg`).
- Resto del port en C#, incluida la lógica de niveles, enemigos, jefes, items y pantallas, traducida del ensamblado original.
