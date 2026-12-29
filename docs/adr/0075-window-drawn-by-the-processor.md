# ADR-0075: The window is drawn by the processor

**Date**: 2026-12-29
**Status**: accepted
**Deciders**: maintainer

## Context

After ADR-0074, about 120 of the 171 MB of Tidhold Sync at rest belonged to the application itself. Most of it came from the graphics card: its driver, and the pictures of the window kept for it, are counted in the memory of the program from the first window on. Yet the window is closed nearly all the time, and shows lists and a progress bar.

## Decision

- The processor draws the window, on Windows and on Linux.
- A setting, `UseGraphicsCard`, gives the drawing back to the graphics card. It is off by default, stands in the settings page, and is read when the application starts, since Avalonia chooses its drawing once.
- With the graphics card, the drawing goes back to the processor by itself when the card cannot be used, as before.

## Alternatives Considered

### Keep the graphics card, with a setting to do without
- **Pros**: nothing changes for those who update.
- **Cons**: nearly nobody would find the setting, and the memory would stay taken for all.
- **Why not**: the difference can hardly be seen, and the memory can.

### Make the window only when it is opened
- **Pros**: nothing is loaded for a window that is never opened.
- **Cons**: the memory of the card is taken at the first opening and never given back.
- **Why not**: it helps until the first opening only. It could be added later.

## Consequences

### Positive
- At rest on 160,000 files in 40,000 folders, the whole application takes about 85 MB instead of 171, and 319 before ADR-0074.
- On Linux, on an almost empty folder, the memory in use goes from 227 to 149 MB. Measured in WSL, whose graphics card is a virtual one.
- The pages look the same. On the four pages compared, at most 0.2 % of the pixels differ enough to be noticed.

### Negative
- Moving content is a little less smooth: 43 to 48 pictures a second instead of 59, on a window of 1040 by 680 as on one of 1920 by 1009.
- While something moves on the whole window, the processor does more: from 20 to 57 % of one core instead of 9 to 17 %. At rest, nothing is drawn.

### Risks
- A slow computer with a very large screen may feel it. The guide then points to the setting. A window of 3840 by 1061 was measured at 45 pictures a second, on a fast processor only.
