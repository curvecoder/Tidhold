# ADR-0015: Visual design of the interface

**Date**: 2026-12-19
**Status**: accepted, layout and kind icons superseded by ADR 0046
**Deciders**: curvecoder, Claude

## Context

Up to T10 the interface used the browser's defaults with a few variables: every row of the file list carried five framed
buttons, folders were names ending in a slash, navigation was a row of underlined links, and the screens before sign-in
stretched across the window. It worked, but it was noisy where people spend their time (the file list) and gave the
product no face. The content Security Policy forbids external resources, so no web font or icon service may be used.

## Decision

One look, described by tokens at the top of `web/src/app.css` and repeated in `web/public/public-link.css`:

- **Character**: calm, orderly, sturdy. The world is a well-kept storeroom with labelled boxes.
- **Colour**: graphite neutrals for every surface and text role (primary, secondary, muted), one ink accent
  (`#1d6175` light, `#86c5d6` dark) for the primary action, the current page and folders, a toned-down red for danger
  only. Light and dark follow the system through `light-dark()`.
- **Where colour lives**: in the content. Photo thumbnails carry it. The chrome stays quiet.
- **Signature detail**: a file's extension shown as a small mono label next to its name, like the tag on a box.
- **Type**: the system font, sizes on a short scale (13, 14, 15, 16, 20), weights 400 to 600, tabular figures, sizes
  and dates in mono.
- **Icons**: Lucide (`@lucide/svelte`, ISC), compiled into the bundle, 16 px with a 1.75 stroke, coloured by their text
  role. Row actions are icon buttons whose name stays in `aria-label` and `title`, so assistive technology and the
  tests read the same names as before.
- **Spacing and shape**: a 4 px grid, controls 36 px high (44 px on phones), radii 8 for controls and 12 for cards.
- **Layout**: a header with the product mark, the sections and the account. The file list in one card. The screens
  before an account is open (sign-in, setup, account link) and the public link page as one centred card.

## Alternatives Considered

### A CSS framework (Tailwind, Pico)
- **Pros**: ready-made scale and components.
- **Cons**: a build step or a large stylesheet for a dozen screens. Pico's look is generic.
- **Why not**: the hand-written stylesheet is under 12 KB and every value is chosen.

### Icons as inline SVG copied by hand
- **Pros**: no dependency.
- **Cons**: paths copied from memory or a website drift and are hard to review.
- **Why not**: the Lucide package tree-shakes to the icons used and keeps their source traceable.

### A self-hosted web font
- **Pros**: the same type on every system.
- **Cons**: 50 to 100 KB more on the first load of a phone, for little gain on screens made of lists and forms.
- **Why not**: the system font reads well and costs nothing.

## Consequences

### Positive
- The file list reads as one block. Actions no longer compete with the names.
- The public link page, the first thing a visitor sees, matches the application.

### Negative
- Icon buttons rely on their tooltip for sighted mouse users who do not know the icons.
- The tokens exist twice (application and public page), since the public page has no script and loads one stylesheet.

### Risks
- A new screen may reintroduce one-off values. The tokens and this ADR are the reference for review.
