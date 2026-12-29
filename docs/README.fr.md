# Documentation de Tidhold

[English version](README.md)

Toutes les pages existent en français (`page.fr.md`) et en anglais (`page.md`), avec le même contenu.

## Utiliser Tidhold

- [Guide utilisateur](user-guide.fr.md) : par où commencer, et comment faire ce dont on a besoin tous les jours.
- [Écrans](user-guide.fr.md#écrans) : une page par écran, avec une capture commentée.
- [Page des liens publics](screens/24-public-links-page.fr.md) : tous vos liens de partage et de dépôt au même endroit,
  pour les prolonger ou les supprimer.
- [Protéger un dossier](guides/protected-folders.fr.md) : empêcher que des photos ou des archives soient modifiées ou
  supprimées.
- [Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md) : installer Tidhold sur un téléphone, puis laisser
  une application envoyer les photos par WebDAV.
- [Synchroniser vos dossiers avec Tidhold Sync](guides/tidhold-sync.fr.md) : installer l'application sous Windows ou
  Linux, choisir les dossiers et les fichiers à synchroniser, et savoir quoi faire quand un fichier a changé des deux côtés.
- [Synchroniser une base KeePass](guides/keepass.fr.md) : utiliser la même base sur un ordinateur et des téléphones,
  avec un mot de passe d'application limité à son dossier, et régler les conflits.
- [Synchroniser agendas et contacts](guides/calendars-and-contacts.fr.md) : retrouver ses agendas et ses contacts sur
  Android (avec DAVx5), iPhone, iPad, Mac et Thunderbird grâce à CalDAV et CardDAV, et partager un agenda.
- [Ouvrir et enregistrer des documents Office](guides/office-documents.fr.md) : ouvrir Tidhold comme un lecteur réseau
  sous Windows, macOS ou Linux, ou directement depuis LibreOffice.

## Administrer un serveur

- [Installer, mettre à jour et revenir en arrière](operations/installation.fr.md) : le script d'installation, les
  archives de chaque version et l'outil `tidholdctl`.
- [Nginx Proxy Manager](operations/nginx-proxy-manager.fr.md) : placer Tidhold derrière ce reverse proxy.
- [Durcir un serveur Tidhold](operations/hardening.fr.md) : protéger le conteneur, le proxy et les sauvegardes.
- [fail2ban](operations/fail2ban.fr.md) : bannir les adresses qui multiplient les échecs de connexion.
- [Si le serveur a été compromis](operations/emergency.fr.md) : verrouiller le serveur et reprendre la main sur un
  compte administrateur.
- [Sauvegardes](operations/backups.fr.md) : copier le serveur chaque nuit sur un autre disque, vérifier les copies et
  les restaurer.
- [Diagnostic et notifications](operations/notifications.fr.md) : voir l'état du serveur, et recevoir les alertes par
  ntfy, par e-mail ou par webhook.
- [API](api.fr.md) : créer des jetons, appeler les routes de `/api/v1`, suivre l'état du serveur dans Home Assistant et
  utiliser les comptes de service.
- [Aperçus](operations/previews.fr.md) : les miniatures, et l'aperçu des documents Office dans un bac à sable.
- [Réglages de Tidhold Sync](sync-configuration.fr.md) : tous les réglages de l'application de synchronisation.
- [Référence de la configuration](configuration.fr.md) : tous les réglages du serveur, avec leur valeur par défaut et
  leur effet.

## Performances et sécurité : les mesures

- [Performances et dimensionnement](operations/capacity.fr.md) : combien de personnes un serveur peut servir, selon son
  processeur, sa mémoire, son disque et son réseau.
- [Résultats des tests de sécurité](operations/security-results.fr.md) : ce qui a été testé, les failles trouvées et
  corrigées, et ce qui n'a pas été vérifié.
- [Lancer les tests de sécurité](operations/security-tests.fr.md) : refaire ces tests sur votre machine.

## Fonctionnement interne

- [Architecture](architecture.fr.md) : les composants, le trajet d'une requête, le stockage, la sécurité, les tâches de
  fond, les mises à jour et les tests.
- [Décisions d'architecture](adr/README.md) (en anglais) : pourquoi chaque choix a été fait.
- [Feuille de route](ROADMAP.md) (en anglais) : ce qui est fait et ce qui vient ensuite.
- [Ajouter ou corriger une langue](translating.fr.md) : traduire l'interface.
- [Politique de sécurité](../SECURITY.fr.md) : signaler une faille.
