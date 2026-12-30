# Freebies design notes

What the plugin relies on in ASF, ASF-ui and Steam, for checking after an update of any of them.

## The page

`ASFFreebiesPlugin/www` is styled as an ASF-ui page, with the same copied rules and icons as ASF-SAM. The tokens, components
and theme hooks are listed in [ASF-SAM's design notes](https://github.com/hemiipatu/ASF-SAM/blob/master/docs/design.md).

## The entry in ASF-ui

- ASF-ui has no hook for plugins, so `AsfUiMenu.cs` serves a copy of ASF's `index.html` with one script tag added,
  `asf-ui-menu.js`. ASF serves only one such copy: with ASF-SAM loaded, Freebies starts from ASF-SAM's and writes the result to
  both places.
- The page shows in a frame over ASF-ui's content area, on the URL hash `#freebies`. Leaving it only hides the frame.
- `commands.js` adds the commands to ASF-ui's Commands page and shows matches under its input, at the end of `.terminal`. It
  takes **Tab** before ASF-ui does while they show. ASF-SAM has its own, built the same way; each only reacts to its own commands.
- The block at the end of `asf-ui-menu.js` runs the side menu and the plugin page settings on UI Config. ASF-SAM carries the
  same block, and the first one on the page does the work for both, so change them together.
- ASF-ui resets a default page it doesn't know to Bots. A plugin page is therefore kept in `asf-plugin-menu`
  (`localStorage`) and opened over ASF-ui's own default page.

If a selector stops matching, `asf-ui-menu.js` leaves ASF-ui as it is, and the page still works at `/Freebies/?standalone=1`.

## Steam collections

Collections are stored in Steam's cloud, through the `CloudConfigStore` service that Valve doesn't document.

- `CloudConfigStore.Download#1` and `Upload#1`, namespace 1. Each collection is one entry, `user-collections.<id>`, with JSON
  as its value. `Core/Wire.cs` reads and writes the messages, as SteamKit2 has no types for them.
- An entry's `timestamp` is a **fixed32**, not a varint. Steam accepts and stores a varint, but the Steam app then can't read
  any of the account's collections. `CollectionsTests.cs` checks the bytes.
- An upload carries the version that was read. When the library changed in between, Steam answers `RemoteFileConflict`, and the
  plugin reads it again.
- Before the first change, the collection is copied to `data/collections`. Dynamic collections are never changed.

## Trimmed ASF

ASF's `win-x64` release leaves out parts of .NET and SteamKit2 that ASF doesn't use. Code that uses one compiles and passes the
tests, then fails inside ASF. `tools/check-trim.sh` checks every member against the released build.
