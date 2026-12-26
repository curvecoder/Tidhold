# Documentation de Tidhold

[English version](README.md)

Chaque page existe en anglais (`page.md`) et en français (`page.fr.md`). Les deux versions disent la même chose.

## Utiliser Tidhold

- [Guide utilisateur](user-guide.fr.md) : pour bien démarrer, faire les tâches courantes et trouver chaque écran.
- [Écrans](user-guide.fr.md#écrans) : une page par écran, avec une capture commentée.
- [Page des liens publics](screens/24-public-links-page.fr.md) : tous les liens de partage et de dépôt de votre compte,
  à prolonger ou à supprimer depuis un seul endroit.
- [Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md) : installer Tidhold sur un téléphone et
  sauvegarder ses photos automatiquement par WebDAV.
- [Synchroniser un dossier avec Tidhold Sync](guides/tidhold-sync.fr.md) : installer l'application sous Windows ou Linux,
  relier un dossier, et ce qui se passe quand un fichier change des deux côtés.
- [Synchroniser une base KeePass](guides/keepass.fr.md) : une même base sur un ordinateur et sur des téléphones, avec un
  mot de passe d'application limité à son dossier, et ce qui se passe en cas de conflit.
- [Synchroniser agendas et contacts](guides/calendars-and-contacts.fr.md) : CalDAV et CardDAV avec DAVx5 sur Android,
  avec l'iPhone, l'iPad et le Mac, et avec Thunderbird, puis le partage d'un agenda avec d'autres comptes.
- [Ouvrir et enregistrer des documents Office](guides/office-documents.fr.md) : un lecteur réseau sous Windows, macOS
  ou Linux, et la connexion WebDAV propre à LibreOffice.

## Administrer un serveur

- [Installer, mettre à jour et revenir en arrière](operations/installation.fr.md) : le script d'installation, les
  archives de chaque version et l'outil `tidholdctl`.
- [Nginx Proxy Manager](operations/nginx-proxy-manager.fr.md) : placer Tidhold derrière un reverse proxy.
- [Durcir un serveur Tidhold](operations/hardening.fr.md) : sécuriser le conteneur, le proxy et les sauvegardes.
- [fail2ban](operations/fail2ban.fr.md) : bannir les adresses qui multiplient les échecs de connexion.
- [Si le serveur a été compromis](operations/emergency.fr.md) : verrouiller le serveur et reprendre la main sur un
  compte administrateur.
- [Sauvegardes](operations/backups.fr.md) : des copies planifiées et vérifiées sur un autre disque, et comment les
  restaurer.
- [Diagnostic et notifications](operations/notifications.fr.md) : la page de diagnostic et les alertes par ntfy, par
  e-mail ou par webhook.
- [API](api.fr.md) : les jetons d'API, les routes de `/api/v1`, l'état du serveur pour Home Assistant et les comptes
  de service.
- [Aperçus](operations/previews.fr.md) : les miniatures, et les aperçus des documents Office produits dans un bac à
  sable.
- [Lancer les tests de sécurité](operations/security-tests.fr.md) : les contrôles de sécurité à faire avant chaque
  version.
- [Capacité et dimensionnement](operations/capacity.fr.md) : ce que peut servir un serveur de 1 à 4 processeurs et de
  256 Mo à 4 Go de mémoire, avec des disques et des réseaux lents ou rapides.
- [Réglages de Tidhold Sync](sync-configuration.fr.md) : chaque réglage de l'application de synchronisation.
- [Référence de la configuration](configuration.fr.md) : chaque réglage, sa valeur par défaut et son effet.

## Fonctionnement interne

- [Architecture](architecture.fr.md) : les composants, le traitement des requêtes, le stockage, la sécurité, les tâches
  de fond, les mises à jour et les tests.
- [Décisions d'architecture](adr/README.md) (en anglais) : les raisons de chaque choix.
- [Feuille de route](ROADMAP.md) (en anglais) : ce qui est fait et ce qui vient ensuite.
- [Ajouter ou corriger une langue](translating.fr.md) : traduire l'interface.
- [Politique de sécurité](../SECURITY.fr.md) : signaler une faille de sécurité.
