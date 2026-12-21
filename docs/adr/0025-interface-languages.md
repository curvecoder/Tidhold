# ADR-0025: Interface languages in one JSON file per language, chosen per account

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

The interface was written in English only. The maintainer's family reads French, and Tidhold is meant to serve other
people later, so a third language must be added without touching the code. The interface is a Svelte application
compiled to static files, with a strict Content Security Policy and no external resources; the server sends error
details in English.

## Decision

Each language is one flat JSON file in `web/src/locales/` (`en.json`, `fr.json`), named after its language tag, with the
key `language.name` giving the language's own name. The build picks up every file in the folder, so adding a language
is adding its file. The interface calls `t('key', values)`, with `{name}` placeholders, and `tn('key', count)` for texts
that depend on a number, which reads `key.one` or `key.other` by the language's plural rules (`Intl.PluralRules`).
English is the fallback for a missing key.

The language shown is the one the account chose (Account > Language, stored in `TidholdUser.Language`, sent with the
sign-in state), else the first browser language that has a file (exact tag, then base language), else English. Sizes and
dates are formatted in the same language. The server accepts only language tags of the form `fr`, `pt-BR` or
`zh-Hant-TW` (`LanguageTag`), since the tag names the file the interface loads.

A test fails when a language lacks an English key, has an empty text or different placeholders, or when the interface
asks for a key that no file has.

## Alternatives Considered

### Alternative 1: an i18n library (svelte-i18n, i18next)
- **Pros**: plural and formatting rules already written, lazy loading of languages
- **Cons**: a runtime dependency and its updates for about 60 lines of code; formats built on ICU message syntax that
  translators find harder to edit than plain text
- **Why not**: `Intl` in the browser covers plurals, numbers and dates

### Alternative 2: translate on the server and send rendered texts
- **Pros**: one place for every text, including server errors
- **Cons**: the interface is static files served before any sign-in; every screen would wait for a request
- **Why not**: the interface owns its texts; server messages are a separate step

### Alternative 3: language from the browser only
- **Pros**: nothing stored
- **Cons**: a shared or borrowed computer shows the wrong language
- **Why not**: the maintainer asked for a choice per user

## Consequences

### Positive
- A new language is one file, checked by the tests, with no change to the code
- The account's choice follows it on every device

### Negative
- All languages are compiled into the interface; fine for a few files of a few kilobytes
- Messages written by the server (validation errors, refusals) stay in English for now

### Risks
- A text added in English only: caught by the parity test, which fails the build
