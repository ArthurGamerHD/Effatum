# Agent notes

## Space Engineers source

Match vanilla behaviour and look from the game's own code, not from screenshots alone: a vanilla screen's sizes,
positions, fonts and colours are in its decompiled `RecreateControls` and the controls it builds.

The decompiled Space Engineers source is a machine-local checkout. Read its absolute path from the single line in
`<repo-root>/se-source.local`. If that file is missing or its path does not hold the needed source, ask the user for
the location, verify it, and save it there as one line. The file is machine-local and must stay untracked
(`.gitignore`).

## Comments and documentation

From the LCD mod's `docs/agents.md`. Applies to this repository, its submodules (`Adk`) and the Acrux UI repository.

1. Do not write comments that explain what the code does; the reader can read the code.
2. Comment only when it adds something the code cannot say:
   - non-obvious game behavior or conventions (e.g. planet north is planet-local `-Y`, not `Up`);
   - the reason code looks unusual (a workaround, an ordering constraint, a whitelist limitation, a deliberate
     choice that would otherwise look like a bug).
3. XML `/// <summary>` docs:
   - API members (types/members exposed to other mods or clients, e.g. through the Acrux bridge/ClientApi, or
     public interfaces): always.
   - Other `public` members: optional.
   - Non-public members (`internal`, `private`, `protected` helpers): never; use a short `//` comment only if
     rule 2 applies.
4. Do not leave commented-out code or debug-only code in commits.
5. Comments use only plain text and characters typed on a regular keyboard: letters, digits, spaces and
   ``"\|<>,.:;?/-_+=*^~´`@#!$%&'()[]{}``. No other non-ASCII characters: no typographic dashes or quotes (`—`, `–`,
   `“”`, `’`), ellipsis (`…`), arrows (`→`), math or Greek symbols (`≈`, `×`, `°`, `π`), bullets or emoji. Write
   `-`, `"`, `'`, `...`, `->`, `~=`, `x`, `deg`, `pi` instead.

## View models

When a control is backed by a view model, do not recreate that view model every frame.

1. Keep view models stable across render/update frames and mutate their value fields when data changes.
2. Recreate or fully refresh view models only when parent layout changes, such as screen size, parent control bounds,
   localization/layout cache invalidation, or a different control composition.
3. Put layout-sensitive cached text, measured values, icon choices, and style values behind explicit layout
   invalidation instead of rebuilding them in normal per-frame updates.
4. Lists and grids should reuse existing item view models keyed by stable model identity whenever possible.
5. View models carry state only (flags, text, content icons, commands, collections), never visual or layout values:
   sizes, margins, fonts, text scales, textures, colours and opacities live in XAML, in 1080p pixels (hosts arrange
   the tree with `VisualTree.ArrangeViewport(bounds, ScreenSpaceScale.For(size))`, which scales it). Values that come
   from the running game (the vanilla toolbar's place, the HUD definition's look, HUD opacity, animations driven by
   real time) are set by the view's code-behind, as element properties or resources it publishes on change.
6. When Acrux lacks an Avalonia markup feature, add it to Acrux (generator and preview builder) and dev-deploy
   rather than working around it in the mod.

## Acrux UI

This mod does not compile Acrux itself. Its UI runs inside the separate **Acrux UI** mod, developed in its own checkout
(the path in the machine-local, untracked `acrux-ui.local`; see that repository's README). This mod references the
signed `Acrux.Sdk` package from `packages/`: its generators emit ClientApi (thin wrappers with the same `Acrux.*` names,
every member forwarding to the toolkit) into the build, plus the Acrux and ADK generators.

1. Do not edit ClientApi; change Acrux (`Framework/` in the Acrux checkout) or its generator, then in the Acrux checkout
   run `dotnet build Tools/Acrux.Templates` (it packs a signed `<version>-dev.<timestamp>` into `Tools/Acrux.Sdk/out`)
   and install the package here (`ACRUX_SDK_URL=file://<checkout>/Tools/Acrux.Sdk/out ./update-acrux.sh <version>`),
   then copy that build's `AcruxPreview.<version>.jar` to `tools/acrux-preview.jar`.
2. The client starts in `AcruxAppSession` through `AcruxUiToolkitClient.Connect`; no UI type may be touched before its
   `OnUiReady` callback runs.
3. Base theme styles come from the toolkit; Effatum-specific styles stay in this mod.
4. Mod scripts may use only Space Engineers-whitelisted language elements and members (no `#pragma`, `GC`, reflection,
   ...), including generated code. MDK's analyzer alone is not sufficient: check new API use with the game's own
   compiler and whitelist (`Tests/check-whitelist.sh` in the Acrux checkout, or `MyScriptCompiler` with
   `MyApiTarget.Mod` in game).
