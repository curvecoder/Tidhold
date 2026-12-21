# Tidhold

Tidhold est un cloud de fichiers auto-hébergé, sobre en mémoire : fichiers, partages entre utilisateurs et liens publics à durée limitée, dans un seul processus, derrière votre propre reverse proxy.

> État : début de développement, pas encore éprouvé en production. Voir [la feuille de route](docs/ROADMAP.md).

## Conception

- Un seul processus ASP.NET Core sert l'API et une interface Svelte compilée. Ni PHP, ni Redis, ni cron, ni serveur de base de données séparé.
- SQLite contient les métadonnées. Les fichiers restent sur le disque, dans des emplacements de stockage modifiables depuis l'interface.
- La sécurité d'abord : vraie adresse du client derrière le proxy, journal de sécurité prêt pour fail2ban ou CrowdSec, limitation de débit, clés d'accès et double facteur, tests de sécurité scriptés.
- Les mises à jour s'installent à côté de la version en place et se défont en une étape.
- Une discussion entre comptes et groupes, que l'administrateur peut désactiver. Les messages arrivent en direct, sans bibliothèque côté navigateur.
- Les versions précédentes d'un fichier remplacé, gardées un temps réglable et restaurées depuis le panneau du fichier.
- Une recherche par nom depuis la barre du haut, dans vos fichiers et dans les dossiers partagés avec vous.
- WebDAV, pour monter vos fichiers sur un ordinateur ou dans une application de téléphone, avec des mots de passe d'application qui n'ouvrent que les fichiers et se révoquent un par un. Les dossiers partagés avec vous sont sous `/dav-shares/`, et un fichier qu'un appareil a verrouillé ne peut pas être modifié par un autre tant qu'il n'est pas libéré.

Les raisons de chaque choix sont dans [les décisions d'architecture](docs/adr/README.md) (en anglais). Le [sommaire de la documentation](docs/README.fr.md) rassemble le [guide utilisateur](docs/user-guide.fr.md), avec une capture de chaque écran, l'[architecture](docs/architecture.fr.md) et les guides d'exploitation.

## Installer

Sur un serveur Debian ou Ubuntu (un conteneur LXC Proxmox suffit), en root :

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

Le script vérifie la signature de la version avant d'installer quoi que ce soit, et met Tidhold à jour quand on le relance. Les archives de version et leur installation sont décrites dans [Installer, mettre à jour et revenir en arrière](docs/operations/installation.fr.md). Les réglages sont listés dans [la référence de la configuration](docs/configuration.fr.md). La plupart se changent aussi dans Administration > Réglages. L'interface est en anglais et en français. [Ajouter ou corriger une langue](docs/translating.fr.md) explique comment en ajouter une autre. Le durcissement du conteneur, du proxy et des sauvegardes est décrit dans [Durcir un serveur Tidhold](docs/operations/hardening.fr.md). La page de diagnostic et les alertes par ntfy ou e-mail sont décrites dans [Diagnostic et notifications](docs/operations/notifications.fr.md). L'installation de Tidhold sur un téléphone et la sauvegarde automatique de ses photos sont décrites dans [Sauvegarder les photos d'un téléphone](docs/guides/photo-backup.fr.md). Les tests de sécurité avant une version sont décrits dans [Lancer les tests de sécurité](docs/operations/security-tests.fr.md). Pour signaler une vulnérabilité, voir [la politique de sécurité](SECURITY.fr.md).

## Compiler depuis les sources

Prérequis : SDK .NET 10, Node.js 22 ou plus récent.

```powershell
npm --prefix web ci
npm --prefix web run build
dotnet run --project src/Tidhold.Server -- --Tidhold:Storage:DataDirectory=C:\TidholdData
```

`./verify.ps1` exécute tout le pipeline qualité : formatage, vérification des types, audit des dépendances, tests et Quality Gate SonarQube. Ses tests dans le navigateur lancent le serveur en HTTPS avec le certificat de développement .NET, qui doit être approuvé une fois par machine : `dotnet dev-certs https --trust`.

## Licence

Tidhold est un logiciel libre sous [licence publique générale GNU Affero v3.0](LICENSE). Quiconque propose une version
modifiée à des utilisateurs à travers un réseau doit en publier le code source.
