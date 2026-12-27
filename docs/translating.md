# Add or correct a language

[Documentation](README.md) · [Version française](translating.fr.md)

The interface of Tidhold is translated with one file per language in `web/src/locales/`. English (`en.json`) is the
reference: every other file has the same keys.

## Choose the language shown

Each person chooses in **Your account > Language**. **Browser language** follows the browser's preferred languages and
falls back to English when none of them has a file.

## Add a language

1. Copy `web/src/locales/en.json` to a file named after the language tag: `de.json` for German, `pt-BR.json` for
   Brazilian Portuguese. A tag is a lowercase language of two or three letters, optionally followed by a script such as
   `Hant` and a region such as `BR` or `419`.
2. Set `language.name` to the language's own name (`Deutsch`, `Português`).
3. Translate every value. Keep the placeholders in braces, such as `{count}` or `{name}`, as they are.
4. Keys ending in `.one` and `.other` are the singular and plural of the same text. Languages with more plural forms
   use `.other` for those.
5. In `web/`, run `npx vitest run src/lib/i18n.test.ts`: it fails if a key is missing, empty, or has different
   placeholders. Then run `npm run build`.

The new language appears in the list without any other change.

## Limits

The journal of the server and the messages of `tidholdctl` are in English in every language.
