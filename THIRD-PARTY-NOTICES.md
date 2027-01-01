# Third-Party Notices

ASF-Freebies is licensed under the GNU General Public License v3 (see [LICENSE](LICENSE)). It contains code, styles
and icons derived from the third-party works below, each under its own licence. These notices are also shipped inside
the plugin package (`plugins/ASFFreebiesPlugin/`).

---

## 1. ASF-ui

- **Project:** ASF-ui, the web interface of ArchiSteamFarm, by JustArchiNET and contributors,
  https://github.com/JustArchiNET/ASF-ui (the build bundled with ArchiSteamFarm 7.0.1.10)
- **Licence:** Apache License 2.0, full text in [LICENSES/Apache-2.0.txt](LICENSES/Apache-2.0.txt)
- **NOTICE file:** ASF-ui does not ship a NOTICE file, so there is no NOTICE text to reproduce.
- **Used in this project (copied and modified):**
  - `ASFFreebiesPlugin/www/style.css`, part 1: ASF-ui's design tokens (CSS custom properties for colours, the six theme
    classes and dark mode), and its `.main-container`, `.container`, `.title`, `.subtitle`, `.button` family,
    `.button-group`, `.form-item__input`, `.form-item__buttons` and breakpoints, copied from ASF-ui's compiled stylesheet with values
    unchanged; adapted for a standalone page
  - `ASFFreebiesPlugin/www/style.css`, tooltip section: ASF-ui's v-tooltip rules (`.tooltip`, `.tooltip-arrow`,
    `.tooltip-inner`, `x-placement`)
  - `ASFFreebiesPlugin/www/tooltip.js`: renders the same tooltip markup as ASF-ui (new code, ASF-ui's markup and
    behaviour as the reference)
- **Modifications:** rules were extracted from ASF-ui's compiled bundle, reformatted, and extended with layout rules
  from ASF-SAM and this project (part 2 of `style.css`).

---

## 2. Font Awesome Free

- **Project:** Font Awesome Free 6.7.2 by Fonticons, Inc., https://fontawesome.com
- **Licence:** icons under Creative Commons Attribution 4.0 International (CC BY 4.0),
  https://creativecommons.org/licenses/by/4.0/ ; see https://fontawesome.com/license/free
- **Used in this project:** `ASFFreebiesPlugin/www/icons.js` contains the SVG path data of the solid icons
  `circle-check`, `clock`, `gift`, `pen-to-square`, `plus`, `rotate-right`, `xmark`. `ASFFreebiesPlugin/www/asf-ui-menu.js` contains the `gift` icon too.
- **Modifications:** none to the icon shapes; they are embedded as inline SVG.
- **Not used:** no Font Awesome fonts (SIL OFL 1.1) or code (MIT) are included.

> Icons: Font Awesome Free by Fonticons, Inc. (https://fontawesome.com), licensed under CC BY 4.0.

---

## 3. ASF-SAM

- **Project:** ASF-SAM by hemiipatu, https://github.com/hemiipatu/ASF-SAM
- **Licence:** zlib License
- **Used in this project (copied and modified):** the plugin's update and ASF-ui menu code
  (`ASFFreebiesPlugin/FreebiesPlugin.Updates.cs`, `ASFFreebiesPlugin/AsfUiMenu.cs`,
  `ASFFreebiesPlugin/www/asf-ui-menu.js`), the page's shared helpers (`theme.js`, `tooltip.js`, parts of `app.js` and
  `style.css`) and the build tools in `tools/`
- **Modifications:** renamed and cut down for this plugin; these are altered versions and not the original software.
  Nothing from Steam Achievement Manager itself is included.

---

## 4. Source Sans Pro

The Freebies page asks the browser to load the Source Sans Pro font from Google Fonts, exactly like ASF-ui does. No font
files are included in this project or its package. (Source Sans Pro is by Adobe, licensed under the SIL Open Font
License 1.1.)

---

## 5. Built against, not redistributed

The plugin is compiled against these libraries, which ArchiSteamFarm already ships. Their code is **not** included
in this project's package:

- **ArchiSteamFarm** by JustArchiNET (Łukasz "JustArchi" Domeradzki), Apache License 2.0,
  https://github.com/JustArchiNET/ArchiSteamFarm (a git submodule here, used only for building)
- **SteamKit2** by SteamRE, GNU Lesser General Public License 2.1, https://github.com/SteamRE/SteamKit

---

## 6. Services

The plugin reads these public services while it runs. Nothing from them is included in this project:

- **Steam** (Valve Corporation): store search, store item details and the change feed
- **ASFinfo's list of free Steam licences**, kept by C4illin,
  https://gist.github.com/C4illin/e8c5cf365d816f2640242bf01d8d3675
- **GamerPower**, https://www.gamerpower.com, only when "Steam keys on other sites" is switched on

Steam is a trademark of Valve Corporation. This project isn't affiliated with Valve, JustArchiNET or GamerPower.
