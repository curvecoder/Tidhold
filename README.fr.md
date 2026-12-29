# Tidhold

[English version](README.md)

Avec Tidhold, vos fichiers restent chez vous, et vous y accédez de partout. Installez-le sur votre propre serveur :
chaque utilisateur y dispose de son espace, accessible depuis un navigateur, un téléphone ou un ordinateur.

Un petit serveur suffit. Avec un processeur et 512 Mo de mémoire, Tidhold couvre les besoins d'une famille
([voir les mesures](docs/operations/capacity.fr.md)).

> Le projet est encore jeune. Gardez une sauvegarde de vos fichiers ailleurs. La
> [feuille de route](docs/ROADMAP.md) (en anglais) présente ce qui est fait et ce qui est prévu.

## Ce que vous pouvez faire

- **Partager** un dossier avec d'autres utilisateurs, ou envoyer un lien à quelqu'un qui n'a pas de compte. Le lien
  expire à la date de votre choix.
- **Revenir en arrière** : quand un fichier est remplacé, l'ancienne version reste disponible pendant une durée que
  l'administrateur choisit.
- **Retrouver un fichier** par son nom, dans vos dossiers comme dans ceux que l'on partage avec vous.
- **Discuter** avec les autres utilisateurs, seul à seul ou en groupe. L'administrateur peut désactiver cette fonction.
- **Ouvrir vos fichiers dans d'autres applications**, sur ordinateur ou sur téléphone, grâce à WebDAV. Chaque appareil
  a son propre mot de passe, que vous pouvez supprimer sans toucher aux autres.
- **Synchroniser un dossier de votre ordinateur** avec Tidhold Sync, sous Windows ou Linux. Cette application est
  encore à l'essai ([voir son guide](docs/guides/tidhold-sync.fr.md)).

Le [guide utilisateur](docs/user-guide.fr.md) présente chaque écran, captures à l'appui.

## Ce qui compte pour l'administrateur

- **Peu de choses à installer.** Tidhold est un seul programme, avec une base SQLite. Pas de PHP, de Redis, de tâche cron
  ni de serveur de base de données. Il se place derrière votre reverse proxy.
- **Des fichiers ordinaires.** Ils sont rangés tels quels sur le disque. L'emplacement se change depuis l'interface.
- **La sécurité.** Connexion à deux facteurs, clés d'accès, limitation du nombre de requêtes, et un journal que fail2ban
  et CrowdSec savent lire. Les
  [résultats des tests de sécurité](docs/operations/security-results.fr.md) sont publiés, avec leurs limites.
- **Des mises à jour sans risque de rester bloqué.** La version précédente reste installée, et une seule commande suffit
  pour y revenir.

La [documentation](docs/README.fr.md) rassemble tous les guides. L'[architecture](docs/architecture.fr.md) décrit le
fonctionnement interne, et les [décisions d'architecture](docs/adr/README.md) (en anglais) en donnent les raisons.

## Installation

Sur un serveur Debian ou Ubuntu (un conteneur LXC sous Proxmox suffit), lancez en root :

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

Le script vérifie la signature de la version avant d'installer quoi que ce soit. Pour les mises à jour suivantes,
`tidholdctl update` suffit.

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
- [Protéger un dossier](docs/guides/protected-folders.fr.md) explique comment empêcher que des photos ou des archives soient
  modifiées ou supprimées.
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
