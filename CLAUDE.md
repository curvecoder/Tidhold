# Tidhold

La charte globale (`~/.claude/CLAUDE.md`) s'applique intégralement ; ce fichier ne contient que ce qui est propre au projet.

## Projet
- Cloud de fichiers auto-hébergé, sobre en mémoire, multi-utilisateurs : fichiers, partages entre utilisateurs, liens publics éphémères ; chat et autres modules plus tard. Sécurité et performance d'abord. Décisions fondatrices : `docs/adr/0001` à `0005`.
- Un seul processus : API ASP.NET Core (Minimal APIs, .NET 10) qui sert aussi l'interface Svelte compilée. Cible : conteneur LXC sur Proxmox derrière Nginx Proxy Manager.
- Solution `Tidhold.slnx`, clé Sonar `Tidhold` :
  - `src/Tidhold.Server` : hôte ASP.NET Core, endpoints, contrôles de santé, fichiers statiques de l'interface (`wwwroot/`, produit par `web/`, ignoré par Git).
  - `web/` : interface Svelte 5 + TypeScript (Vite, Vitest, svelte-check), compilée dans `src/Tidhold.Server/wwwroot`.
  - `tests/Tidhold.Server.Tests` : tests d'intégration (`WebApplicationFactory`), xUnit, AwesomeAssertions.
  - `tests/Tidhold.Architecture.Tests` : NetArchTest et scans de sources.
  - `tests/Tidhold.Tests.E2E` : Playwright (Règle 13).
  - `tools/Tidhold.SecurityScan` (tests : `tests/Tidhold.SecurityScan.Tests`) : alimentation de l'instance de test et évaluation des rapports de la suite de sécurité (ADR 0014).

## Réglages (Règle 18)
- Aucune valeur en dur : tout réglage est une propriété d'une classe `*Options` ou `*Settings` avec `SectionName` sous `Tidhold:`, validée au démarrage, présente dans `src/Tidhold.Server/appsettings.json` et décrite dans `docs/configuration.md` et `.fr.md`. `ConfigurationRulesTests` le vérifie.

## Langue
- Code, commentaires, commits et ADR en anglais. Documentation utilisateur en anglais et en français à contenu identique (`X.md` et `X.fr.md`).

## Commandes
- Interface : `npm --prefix web ci`, `npm --prefix web run check`, `npm --prefix web test`, `npm --prefix web run build`.
- Boucle rapide .NET : `dotnet build Tidhold.slnx -v q -nologo -clp:ErrorsOnly` puis `dotnet test --project tests/<Projet> --no-build --filter-class "*<Classe>"` (Microsoft.Testing.Platform, xunit v3).
- Les tests E2E servent `src/Tidhold.Server/wwwroot` : lancer `npm --prefix web run build` avant `dotnet test` si l'interface a changé. Ils tournent en HTTPS avec le certificat de développement .NET, qui doit être approuvé (`dotnet dev-certs https --trust`, une fois par machine).
- Tests de sécurité, hors `verify.ps1`, avant chaque version : `./scripts/Test-Security.ps1` (Docker requis ; voir `docs/operations/security-tests.md`).
- Validation : `./verify.ps1` (SonarQube sur `http://localhost:9000`, jeton dans `SONAR_TOKEN` ou `.sonar-token`).

## Suivi
- Décisions : `docs/adr/`. Feuille de route : `docs/ROADMAP.md`. Note d'avancement : `docs/progress.md`.
