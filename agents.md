# Agent notes

## Space Engineers source

Match vanilla behaviour and look from the game's own code, not from screenshots alone: a vanilla screen's sizes,
positions, fonts and colours are in its decompiled `RecreateControls` and the controls it builds.

The decompiled Space Engineers source is a machine-local checkout. Read its absolute path from the single line in
`<repo-root>/se-source.local`. If that file is missing or its path does not hold the needed source, ask the user for
the location, verify it, and save it there as one line. The file is machine-local and must stay untracked
(`.gitignore`).
