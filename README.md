# Versionist

A Jellyfin 12.4 plugin that shows the **edition** of each movie — Theatrical Cut, Director's Cut,
Extended, Unrated, IMAX… — next to its title, so that several copies of the same film can be told apart.

| Where | What you see |
|---|---|
| Web app, Jellyfin Media Player / Desktop — grid | a coloured line under the title |
| Web app — list | a coloured label right of the title |
| Web app — movie page | a coloured badge right of the big title, and a ✎ button for administrators |
| Web app — home rows, search results | a coloured line under the title |
| Web app — video player, now playing bar | a coloured label right of the title (the version being played) |
| Other apps (Android TV, Swiftfin, Findroid, Kodi…) | the title becomes `Title · Edition` |
| Version selector of a grouped movie (every app) | each version is named after its edition |

Nothing is written to the library or to the media files: titles are changed in the API responses only.

## Screenshots

Library, grid view:

![Grid view](docs/screenshots/en/grid.png)

Library, list view:

![List view](docs/screenshots/en/list.png)

Movie page:

![Movie page](docs/screenshots/en/details.png)

Home ("Recently added") and search:

![Home](docs/screenshots/en/home.png)

![Search](docs/screenshots/en/search.png)

Video player:

![Player](docs/screenshots/en/player.png)

Labels follow the language of the web app — the same screens in French are in
[docs/screenshots/fr](docs/screenshots/fr): *Version cinéma*, *Version longue*, *Version internationale*, *Remasterisé*.

## Installation

Dashboard › Plugins › Repositories › add
`https://raw.githubusercontent.com/Malsharaan/jellyfin-plugin-versionist/main/manifest.json`,
then install **Versionist** from the catalogue and restart the server.

## How editions are found

1. **Administrator's choice** — on the movie page, the ✎ button opens a dialog where each version
   can be set to a type, to a free text (with its own colour), to "no edition", or back to automatic.
   Choices are stored by file path in `plugins/Jellyfin.Plugin.Versionist/overrides.json`
   (the plugin's data folder) and survive rescans.
2. **Plex / Radarr tag** in the file or folder name: `Alien (1979) {edition-Director's Cut}.mkv`.
   A tag matching no known type is shown as free text.
3. **Keywords** searched in the file name *after the year*, ignoring case, accents and punctuation:
   `A Knight's Tale (2001) - Extended Cut … .mkv` → Extended Cut. Searching after the year keeps titles
   such as *Uncut Gems (2019)* or *The Final Cut (2004)* from being taken for editions.
   When several keywords match, the earliest one in the name wins.

Built-in types: Director's Cut, Extended, Theatrical, Unrated, Uncut, Final Cut, Ultimate, International,
Alternate, Special Edition, Anniversary, Remastered, IMAX. Each has multilingual keywords
(e.g. *Version longue*, *Langfassung*, *Versión extendida*).

## Configuration (Dashboard › Plugins › Versionist)

- **Editions** — enable/disable a type, change its colour (with a preview on a dark background),
  its label in each language and its detection keywords; add custom types; restore defaults.
- **Languages** — built in: English, French, German, Spanish, Italian, Portuguese, Dutch.
  Add any language code (`pl`, `ru`, `pt-BR`…) and type the labels; export / import translations as JSON.
  Missing labels fall back to the base language (`pt-BR` → `pt`), then to English.
- **Other apps** — title suffix on/off, separator, list of apps that show coloured labels themselves
  (matched against the `Client` name the app declares; default: Jellyfin Web, Jellyfin Media Player,
  Jellyfin Desktop, and Jellyfin Android / Jellyfin iOS, which show the server's web app), renaming of grouped versions,
  language for apps that send no `Accept-Language` (default: server display language).

The web app uses the language of its own interface.

## How it works

- `WebInjectionStartupFilter` — an ASP.NET Core startup filter registered by the plugin adds a
  middleware that inserts `<script src="/Versionist/client.js">` into `web/index.html` as it is served.
  The jellyfin-web folder is never modified.
- `Web/versionist.js` — watches the page (`MutationObserver`) for cards (`.card[data-id]`),
  list items (`.listItem[data-id]`) and the movie page (`.nameContainer`), asks
  `GET /Versionist/Items?ids=…&lang=…` in batches and inserts the labels.
- `TitleSuffixFilter` — an MVC result filter on `BaseItemDto` / `QueryResult<BaseItemDto>` /
  `PlaybackInfoResponse` responses: suffixes movie names for non-rich clients and renames the media
  sources of grouped movies.

### API

| Method | Route | Access |
|---|---|---|
| GET | `/Versionist/Items?ids=a,b&lang=fr` | signed-in user |
| GET | `/Versionist/Items/{itemId}?lang=fr` | signed-in user |
| POST / DELETE | `/Versionist/Items/{itemId}/Sources/{sourceId}` body `{Key, Text, Color}` | administrator |
| GET | `/Versionist/Editions?lang=fr` | signed-in user |
| GET | `/Versionist/Catalog` | administrator |
| GET | `/Versionist/client.js`, `/Versionist/client.css` | public |

## Development

```powershell
dotnet test
./scripts/deploy-local.ps1   # build, install into the local server, restart it
```

## License

GPL-3.0
