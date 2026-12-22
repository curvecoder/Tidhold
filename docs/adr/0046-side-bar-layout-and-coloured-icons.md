# ADR 0046: Side bar layout, account menu and coloured icons drawn in-house

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

ADR 0015 put the sections, the search field and the account in one header. With chat, activity, calendars and
administration added since, the header held too many links, wrapped on two lines on narrow windows, and gave no place
to the storage gauge. The file kind icons were Lucide outlines in one colour, hard to tell apart in a long list. The
maintainer chose the "classic side bar" layout from three mock-ups.

## Decision

- **Layout**: a side bar of 248 px with the product mark, the sections grouped under quiet labels (files,
  communication, server for administrators) and the storage gauge at the bottom. A top bar with the search field, an
  activity bell on phones, and an account menu opened from the initials of the person.
- **Menus**: one `PopupMenu` component follows the WAI-ARIA menu button pattern (arrows, Home, End, Escape, focus
  returned to the button, closing on a click outside). It serves the account menu and the **New** menu of the files
  screen, which gathers new folder and the uploads.
- **Phones**: below 48 rem the side bar becomes a modal drawer, opened from a menu button, with a focus trap, the page
  behind made inert, and closing on Escape or navigation.
- **Icons**: file kind and section icons are filled shapes drawn in `web/src/lib/icons.ts` and rendered by one
  `Icon.svelte` component. Each shape is a list of paths with a role (fill, soft, detail, line), coloured through CSS
  classes and `--tone-*` tokens that have a light and a dark value. No inline style, so the strict CSP holds. Row
  actions keep their Lucide outlines.
- **Calendars and contacts** leave the account page for a screen of their own, reachable from the side bar and the
  account menu.

## Alternatives Considered

### Keep the header and add a dropdown for the extra sections
- **Pros**: smaller change.
- **Cons**: the sections stay hidden behind one more click, and the gauge still has no place.
- **Why not**: the maintainer chose the side bar.

### A coloured icon set from a package
- **Pros**: drawn by a designer.
- **Cons**: most sets are outlines or ship as a font or sprite loaded at run time. Filled sets with a free licence
  rarely cover file kinds and sections together.
- **Why not**: about thirty shapes on a 24 px grid are short enough to draw and review in one file, tested for valid
  paths.

## Consequences

### Positive
- Every section is one click away and the active one is visible. Unread counts sit next to their section.
- File kinds read at a glance through colour as well as shape.

### Negative
- The side bar takes 248 px on computers.
- Two icon styles live together: filled colour for kinds and sections, outlines for row actions.

### Risks
- A new section must find its group in the side bar and its icon in `icons.ts`, with a tone in both themes.
