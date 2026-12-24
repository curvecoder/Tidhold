# Tidhold

Tidhold est un cloud personnel que vous hébergez vous-même, et qui consomme peu de mémoire. Il range vos fichiers, les
partage entre utilisateurs et crée des liens publics qui expirent. Le tout tient dans un seul programme, à placer
derrière votre propre reverse proxy.

> Tidhold est en cours de développement. Il n'a pas encore été essayé en production. Voir
> [la feuille de route](docs/ROADMAP.md).

## Principes

- Un seul programme. Un processus ASP.NET Core sert l'API et l'interface Svelte compilée. Il n'y a ni PHP, ni Redis, ni
  tâche cron, ni serveur de base de données à installer à côté.
- Des fichiers ordinaires. Une base SQLite garde les informations sur les fichiers. Les fichiers eux-mêmes restent sur
  le disque, dans des emplacements de stockage que vous modifiez depuis l'interface.
- La sécurité d'abord. Tidhold connaît la vraie adresse des visiteurs derrière le proxy. Il tient un journal de sécurité
  que fail2ban et CrowdSec savent lire, et il limite le nombre de requêtes. Il accepte les clés d'accès et la connexion
  à deux facteurs. Des tests de sécurité automatisés le vérifient.
- Des mises à jour réversibles. Chaque version s'installe à côté de la précédente. Pour revenir en arrière, une seule
  étape suffit.
- Une discussion entre comptes et groupes, que l'administrateur peut désactiver. Les messages arrivent en direct, sans
  bibliothèque à charger dans le navigateur.
- Les anciennes versions d'un fichier remplacé sont gardées pendant une durée réglable. Vous les restaurez depuis le
  panneau du fichier.
- Une recherche par nom, depuis la barre du haut, dans vos fichiers et dans les dossiers partagés avec vous.
- WebDAV, pour ouvrir vos fichiers depuis un ordinateur ou depuis une application de téléphone. Chaque appareil reçoit
  son propre mot de passe d'application. Ce mot de passe n'ouvre que les fichiers et se révoque séparément. Les dossiers
  partagés avec vous se trouvent sous `/dav-shares/`. Quand un appareil verrouille un fichier, aucun autre ne peut le
  modifier avant qu'il soit libéré.

Les raisons de ces choix sont expliquées dans [les décisions d'architecture](docs/adr/README.md) (en anglais). Le
[sommaire de la documentation](docs/README.fr.md) rassemble le [guide utilisateur](docs/user-guide.fr.md), qui présente
chaque écran avec une capture, l'[architecture](docs/architecture.fr.md) et les guides d'administration du serveur.

## Installation

Sur un serveur Debian ou Ubuntu (un conteneur LXC sous Proxmox suffit), lancez en root :

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

Le script vérifie la signature de la version avant d'installer quoi que ce soit. Si vous le relancez plus tard, il met
Tidhold à jour.

Pour aller plus loin :

- [Installer, mettre à jour et revenir en arrière](docs/operations/installation.fr.md) décrit les archives de version
  et leur installation.
- [La référence de la configuration](docs/configuration.fr.md) liste tous les réglages. La plupart se modifient aussi
  dans Administration > Réglages.
- L'interface existe en anglais et en français. [Ajouter ou corriger une langue](docs/translating.fr.md) explique comment
  en ajouter une autre.
- [Durcir un serveur Tidhold](docs/operations/hardening.fr.md) traite de la sécurité du conteneur, du proxy et des
  sauvegardes.
- [Diagnostic et notifications](docs/operations/notifications.fr.md) présente la page de diagnostic et les alertes par
  ntfy ou par e-mail.
- [Sauvegarder les photos d'un téléphone](docs/guides/photo-backup.fr.md) explique comment installer Tidhold sur un
  téléphone et sauvegarder ses photos automatiquement.
- [Passer de Nextcloud à Tidhold](docs/guides/nextcloud-migration.fr.md) explique comment transférer les comptes, leurs
  fichiers, leurs agendas et leurs contacts.
- [Lancer les tests de sécurité](docs/operations/security-tests.fr.md) décrit les contrôles à faire avant chaque
  version.
- Pour signaler une faille de sécurité, consultez [la politique de sécurité](SECURITY.fr.md).

## Compiler depuis les sources

Il vous faut le SDK .NET 10 et Node.js 22 ou une version plus récente.

```powershell
npm --prefix web ci
npm --prefix web run build
dotnet run --project src/Tidhold.Server -- --Tidhold:Storage:DataDirectory=C:\TidholdData
```

`./verify.ps1` lance toutes les vérifications de qualité : formatage, contrôle des types, audit des dépendances, tests
et Quality Gate SonarQube. Les tests dans le navigateur démarrent le serveur en HTTPS avec le certificat de
développement de .NET. Il faut approuver ce certificat une fois sur chaque machine, avec
`dotnet dev-certs https --trust`.

## Licence

Tidhold est un logiciel libre, publié sous la [licence publique générale GNU Affero v3.0](LICENSE). Si vous mettez une
version modifiée de Tidhold à la disposition d'autres personnes sur un réseau, vous devez publier son code source.
