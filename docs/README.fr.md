# Documentation de Tidhold

[English version](README.md)

Chaque page existe en anglais (`page.md`) et en français (`page.fr.md`), avec le même contenu.

## Utiliser Tidhold

- [Guide utilisateur](user-guide.fr.md) : premiers pas, tâches courantes et liste des écrans.
- [Écrans](user-guide.fr.md#écrans) : une page par écran, avec une capture annotée.
- [Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md) : installer Tidhold sur un téléphone et
  sauvegarder ses photos par WebDAV.

## Faire tourner un serveur

- [Installer, mettre à jour et revenir en arrière](operations/installation.fr.md) : le script d'installation, les
  archives de version et `tidholdctl`.
- [Nginx Proxy Manager](operations/nginx-proxy-manager.fr.md) : placer Tidhold derrière un reverse proxy.
- [Durcir un serveur Tidhold](operations/hardening.fr.md) : le conteneur, le proxy et les sauvegardes.
- [fail2ban](operations/fail2ban.fr.md) : bannir les adresses qui échouent sans cesse à se connecter.
- [Si le serveur a été compromis](operations/emergency.fr.md) : verrouiller le serveur et reprendre un compte
  administrateur.
- [Diagnostic et notifications](operations/notifications.fr.md) : la page de diagnostic et les alertes par ntfy,
  e-mail ou webhook.
- [API](api.fr.md) : les jetons d'API, les routes de `/api/v1`, l'état du serveur pour Home Assistant et les comptes
  de service.
- [Aperçus](operations/previews.fr.md) : miniatures et aperçus de documents Office dans un bac à sable.
- [Lancer les tests de sécurité](operations/security-tests.fr.md) : les contrôles de sécurité avant une version.
- [Capacité et dimensionnement](operations/capacity.fr.md) : ce que supporte un serveur selon ses processeurs, sa
  mémoire, son disque et son réseau.
- [Référence de la configuration](configuration.fr.md) : chaque réglage, son défaut et son effet.

## Comment Tidhold est construit

- [Architecture](architecture.fr.md) : composants, chaîne de traitement des requêtes, stockage, modèle de sécurité,
  services d'arrière-plan, mises à jour et tests.
- [Décisions d'architecture](adr/README.md) (en anglais) : les raisons de chaque choix.
- [Feuille de route](ROADMAP.md) (en anglais) : ce qui est fait et ce qui vient ensuite.
- [Ajouter ou corriger une langue](translating.fr.md) : traduire l'interface.
- [Politique de sécurité](../SECURITY.fr.md) : signaler une vulnérabilité.
