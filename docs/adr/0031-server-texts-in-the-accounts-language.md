# ADR-0031: Server texts in the account's language, from the interface's files

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

The interface speaks the account's language (ADR 0025), but the server wrote every error title and detail, and every
alert, in English, so a French screen showed English sentences. About 130 texts are written in about 60 places of the
code. Some carry values, such as a size limit. Adding a language must stay a matter of adding one file.

## Decision

The server reads the translation files of the interface, copied next to it in `locales/` by the build, and uses their keys
that start with `server.`. In the English file each key holds a server text as a template, `{name}` standing for a value
the code puts in. When the server writes an error, it finds the template the English text matches, takes the same key in
the request's language and puts the same values in. The code keeps writing English and needs no key at each call.

The request's language is the first of its `Accept-Language` header that has a file, else English. The interface sends
the language the account chose, and WebDAV clients send the system's. Alerts are written in
`Tidhold:Notifications:Language`. A test fails when a text the server sends has no template in the English file, and the
interface's tests already fail when another language lacks a key or changes its placeholders.

## Alternatives Considered

### A message key at each call
- **Pros**: no matching of texts.
- **Cons**: 130 call sites to change, and the code no longer reads as the message it sends.
- **Why not**: matching is exact and tested. It keeps the code as it is.

### Stable error codes translated by the interface
- **Pros**: the server sends no prose.
- **Cons**: alerts and WebDAV clients have no interface to translate them.
- **Why not**: the texts would still be needed on the server.

## Consequences

### Positive
- A French account reads French errors. A new language file translates the server too.

### Negative
- Changing an English text means changing its template in every language file. The test points at the text.

### Risks
- A template that matches another text by accident: templates are anchored at both ends and compared after the exact
  texts, which never match a template.
