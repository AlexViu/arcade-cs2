# Arcade

Plugin de [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) para CS2: minijuegos retro para los
jugadores que están **muertos o de espectador** mientras esperan a reaparecer. Hecho para el servidor de minigames de
Random Picks.

Juegos:

| Juego | Comando | Controles |
|---|---|---|
| **Bloques** (piezas que caen) | `!bloques` | A/D mover · W girar · S bajar · E caer de golpe |
| **Snake** | `!snake` | W/A/S/D dirección |
| **Pong** (contra la CPU o 1v1) | `!pong` / `!pong <nombre>` | W/S pala |
| **Buscaminas** | `!buscaminas` | W/A/S/D cursor · E descubrir · F bandera |
| **Laberinto** (come los puntos, huye de los fantasmas) | `!laberinto` | W/A/S/D mover |

En todos: **R** vuelve al menú (o sale), y al acabar la partida **E** juega otra vez.

## Uso

- `!arcade` o `!juegos` abre el menú (W/S para elegir, E para jugar, R para salir). El mismo comando lo cierra.
- Solo se puede jugar muerto o de espectador. Al reaparecer el juego se cierra solo.
- Al morir sale un aviso en el chat con `!arcade` (como mucho una vez cada 5 minutos por jugador).
- Al acabar una partida se dice tu puntuación y tu mejor marca; si alguien bate el récord de un juego, se anuncia en el chat.
  Los récords se guardan en memoria: se pierden al reiniciar el servidor o recargar el plugin.

### Pong 1v1

1. Estando muerto, `!pong <nombre>` reta a otro jugador muerto o de espectador (basta parte del nombre).
2. El retado recibe un aviso y responde con `!aceptar` o `!rechazar` (también `!accept` / `!decline`). El reto caduca a los
   30 segundos.
3. Quien reta juega con la pala izquierda (azul) y el rival con la derecha (roja). Gana el primero en llegar a 5.
4. Si uno pulsa R, reaparece o se desconecta, gana el otro. El resultado se anuncia a los dos.

## Cómo se dibuja

Hay tres formas, y se elige por jugador en este orden:

1. **HUD Panorama** (`"Panorama": true`). Panel propio con el tablero hecho de casillas, panel lateral (puntos, récord,
   pieza siguiente, barra de progreso, controles con las teclas dibujadas) y menú de juegos, con el estilo de la tienda
   de StoreHud. Necesita el panel en el addon de la Workshop (ver abajo). Es el único modo con Buscaminas y Laberinto.
2. **Panel de menús de RandomPicksHud** (`"UseHud": true`, si RandomPicksHud está instalado). Menú, puntos y controles en
   su panel; el tablero en el HTML del centro de la pantalla.
3. **HTML del centro**: todo en el panel central (`PrintToCenterHtml`).

Las teclas se leen de los botones del "pawn" que controla el jugador, que estando muerto es el de observador.

## Instalación

1. Descomprime `Arcade.zip` de la [release](../../releases) en `game/csgo/`. Queda así:
   ```
   addons/counterstrikesharp/plugins/Arcade/Arcade.dll
   addons/counterstrikesharp/plugins/Arcade/Arcade.deps.json
   addons/counterstrikesharp/plugins/Arcade/lang/es.json, en.json
   ```
2. Crea la carpeta `addons/counterstrikesharp/configs/plugins/Arcade/` con permisos para el usuario del servidor, o
   CounterStrikeSharp no podrá generar el fichero de configuración.
3. `css_plugins load Arcade` o reinicia el servidor.

Opcional: RandomPicksHud con su API compartida (`shared/RandomPicksHudApi`) para los modos 1 y 2. Sin él funciona
en el modo 3.

Requiere CounterStrikeSharp 1.0.375 o superior.

## Panel Panorama (addon de la Workshop)

El cliente de CS2 solo enseña una `custom_hud_layout`, así que el panel va **dentro del layout de RandomPicksHud**
(`randompicks_hud.xml`), igual que la tienda de StoreHud o el aviso de logros. Los ficheros están en `addon/`:

| Fichero | |
|---|---|
| `gen-arcade.sh` | Genera `arcade.xml` (el panel) y `arcade.css` (sus estilos) |
| `apply-arcade.sh <carpeta panorama>` | Los inserta en `layout/custom_game/randompicks_hud.xml` y `styles/custom_game/randompicks_hud.css`, sustituyendo el bloque `Arcade:begin … Arcade:end` si ya estaba |

```bash
bash addon/gen-arcade.sh
bash addon/apply-arcade.sh "<CS2>/content/csgo_addons/<tu_addon>/panorama"
```

`apply-arcade.sh` deja copias `.bak-*` junto a los ficheros: sácalas de la carpeta del addon antes de publicar.
Después compila el layout desde `game/bin/win64` de CS2 (compila también el CSS) y republica el addon:

```
resourcecompiler.exe -nop4 -f -i "<CS2>\content\csgo_addons\<tu_addon>\panorama\layout\custom_game\randompicks_hud.xml"
```

Por último, con el addon ya descargado en el servidor (MultiAddonManager: `mm_download_addon <id>` y reinicio), pon
`"Panorama": true` en la configuración y recarga el plugin. Si lo activas antes de que los jugadores tengan el addon
nuevo, no verán nada.

Notas:

- La validación de `custom_hud` rechaza el layout entero si hay un atributo no permitido: el panel solo usa `id`,
  `class`, `hittest` y `text`.
- Los tamaños de tablero de `gen-arcade.sh` tienen que coincidir con `PanoramaSizes` de `src/ArcadePlugin.cs`.
- Todo va por jugador: clases con `SetHasClassForPlayer` y textos con `SetDialogVariableStringForPlayer`. Solo se envían
  las casillas que cambian, con un máximo por tick (`HudCellsPerTick`), así que un redibujado grande se reparte en
  varios ticks. Cuando RandomPicksHud recrea su entidad o entra un jugador, se reenvía todo.
- Clases del panel: `hidden`, `sel`, `win`, `G<juego>` en el tablero, `K<n>` en cada casilla (tipos en
  `src/Games/Kinds.cs`), `cur` (cursor), `n1`…`n8`/`nf`/`nm` (números del buscaminas) y `p0`…`p10` (progreso).

## Configuración

`addons/counterstrikesharp/configs/plugins/Arcade/Arcade.json`:

| Opción | Por defecto | |
|---|---|---|
| `Language` | `es` | Idioma de todos los textos (`lang/`). Vacío: el de cada jugador |
| `Panorama` | `false` | Usar el panel Panorama (solo con el addon publicado) |
| `HudLayout` | `panorama/layout/custom_game/randompicks_hud.xml` | Entidad `custom_hud_layout` en la que se escribe (la de RandomPicksHud) |
| `HudCellsPerTick` | `40` | Máximo de actualizaciones de casillas por tick y jugador |
| `Mines` | `22` | Minas del buscaminas (tablero de 12x12) |
| `ChallengeSeconds` | `30` | Tiempo para aceptar un reto de Pong |
| `DeathHint` / `DeathHintCooldownSeconds` | `true` / `300` | Aviso de `!arcade` al morir |
| `AnnounceRecords` | `true` | Anunciar récords en el chat |
| `UseHud` | `true` | Usar el panel de menús de RandomPicksHud cuando no hay panel Panorama |
| `Cell`, `EmptyColor`, `GridFontClass` | `■`, `#1e1e1e`, `fontSize-s` | Aspecto del tablero en el HTML del centro |
| `BlocksWidth`/`BlocksHeight`, `SnakeWidth`/`SnakeHeight`, `PongWidth`/`PongHeight` | 10x13, 16x10, 20x9 | Tamaños en el HTML del centro (13 filas es lo que cabe) |
| `RepeatDelayTicks` / `RepeatRateTicks` | `12` / `4` | Repetición al mantener una tecla |

## Compilar

```bash
dotnet build -c Release
```

La salida está en `bin/Release/net10.0/` (`Arcade.dll`, `Arcade.deps.json`, `lang/`). `lib/RandomPicksHudApi.dll` es
la API compartida de RandomPicksHud; no se copia a la salida porque la carga el servidor.

## Estructura

```
src/ArcadePlugin.cs    Comandos, eventos, sesiones, bucle por tick y modo de dibujo por jugador
src/Versus.cs          Retos de Pong 1v1
src/Draw.cs            Dibujo en el panel Panorama, en el panel de RandomPicksHud y en el HTML del centro
src/PanoramaHud.cs     Escritura en la custom_hud_layout con caché por jugador y límite por tick
src/HudBridge.cs       API de menús de RandomPicksHud
src/Games/             Los juegos (cada uno es una rejilla de tipos de casilla)
addon/                 Generador del panel Panorama
lang/                  Textos (es, en)
```

## Licencia

MIT
