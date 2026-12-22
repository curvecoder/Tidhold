# Si le serveur a été compromis

Ce guide sert quand vous pensez que quelqu'un s'est introduit sur votre serveur Tidhold. Par exemple, le journal de
sécurité montre une connexion que vous ne reconnaissez pas, un réglage a changé sans que personne n'y touche, un fichier
a été partagé par on ne sait qui, ou un administrateur ne peut plus se connecter. Il vous faut un shell sur le serveur,
en root, et quelques minutes.

Les étapes, dans l'ordre :

1. [Verrouiller le serveur](#1-verrouiller-le-serveur) : plus personne n'entre, sauf les administrateurs.
2. [Comprendre ce qui s'est passé](#2-comprendre-ce-qui-sest-passé) grâce au journal de sécurité et à l'activité.
3. [Reprendre un compte administrateur](#3-reprendre-un-compte-administrateur) si le vôtre est perdu ou a été pris.
4. [Lever le verrouillage](#4-lever-le-verrouillage) une fois le serveur assaini.

## 1. Verrouiller le serveur

```sh
tidholdctl lockdown
```

La commande redémarre le serveur. Au retour :

- Tout le monde est déconnecté, administrateurs compris. Chaque session prend fin dès sa requête suivante.
- Les mots de passe d'application sont révoqués. Les clients WebDAV et les applications de téléphone cessent donc de
  synchroniser.
- Les jetons d'API sont révoqués, ceux des administrateurs compris. Les scripts et Home Assistant perdent donc leur
  accès.
- Les liens d'invitation et de réinitialisation pas encore utilisés ne marchent plus.
- Les liens publics et les liens de dépôt répondent comme s'ils n'existaient pas. Ils ne sont pas supprimés et
  remarcheront une fois le verrouillage levé. Leurs propriétaires les voient marqués comme suspendus.
- Seuls les administrateurs peuvent se connecter. Les autres lisent que le serveur est momentanément fermé.

Le verrouillage tient malgré les redémarrages et les mises à jour. Il dure jusqu'à ce que vous le leviez.

Le serveur n'accepte la demande que de root. Un fichier de demande qui est un lien, qui n'appartient pas à root ou que
d'autres comptes peuvent modifier est refusé, et `journalctl -u tidhold` dit pourquoi.

## 2. Comprendre ce qui s'est passé

Connectez-vous en administrateur. Un bandeau rouge en haut de l'administration rappelle que le serveur est verrouillé.

- Lisez le journal de sécurité, `logs/security.log` dans le dossier de données (`/var/lib/tidhold` par défaut).
  Cherchez les événements `setting-changed` et `allowed-networks-changed`, et les connexions depuis des adresses
  inconnues. Son format est décrit dans [fail2ban](fail2ban.fr.md).
- Parcourez l'activité. Elle montre les réglages et les listes de réseaux modifiés par les autres administrateurs.
- Dans **Administration > Utilisateurs**, vérifiez qui est administrateur et désactivez tout compte que vous ne
  reconnaissez pas.
- Vérifiez **Administration > Réseaux bloqués**, **Réseaux autorisés**, puis **Réglages**.
- Regardez aussi le serveur lui-même : `journalctl -u tidhold`, les comptes du système et le proxy placé devant Tidhold.

Si l'intrus a obtenu un shell sur le serveur, le verrouillage ne suffit pas. Réinstallez le serveur sur un système sain
et restaurez vos données depuis une sauvegarde antérieure à l'intrusion (voir
[Durcir un serveur Tidhold](hardening.fr.md)).

## 3. Reprendre un compte administrateur

Cette commande sert quand un administrateur a perdu son mot de passe et ses seconds facteurs, ou quand quelqu'un
d'autre s'est emparé du compte :

```sh
tidholdctl recover-admin <nom-utilisateur>
```

La commande redémarre le serveur. Le compte est alors déconnecté partout. Son mot de passe, son application
d'authentification, ses clés d'accès et ses mots de passe d'application sont supprimés. S'il était désactivé, il est
réactivé. La commande affiche un lien utilisable une seule fois, pendant 30 minutes
(`Tidhold:Releases:RecoveryLinkLifetime`, un jour au plus) :

```
https://cloud.example.org/#/link/Q2hhbmdlIG1lIHRvIGEgcmVhbCB0b2tlbiwgcGxlYXNl
```

Si `Tidhold:Releases:PublicAddress` n'est pas renseigné dans `/etc/tidhold/tidholdctl.json`, le lien commence par
`/#/link/`. Ajoutez devant l'adresse à laquelle vous ouvrez Tidhold. Ouvrez le lien dans un navigateur, choisissez un
nouveau mot de passe et connectez-vous. L'administration demande un second facteur : configurez de nouveau
l'application d'authentification ou une clé d'accès dans **Votre compte**.

Ne transmettez ce lien qu'en main propre. Quiconque l'obtient peut prendre le compte.

Pour donner le rôle d'administrateur à un compte qui ne l'a pas, par exemple quand le seul compte administrateur a
disparu, ajoutez `--make-administrator` :

```sh
tidholdctl recover-admin <nom-utilisateur> --make-administrator
```

Si le serveur ne peut pas appliquer la demande, par exemple parce qu'aucun compte ne porte ce nom, la commande le
signale et la raison figure dans `journalctl -u tidhold`. Rien n'est modifié dans ce cas.

Les autres administrateurs voient la reprise dans leur activité. Le journal de sécurité note
`admin-recovery-requested` puis `admin-recovery-used`.

## 4. Lever le verrouillage

Quand le serveur vous inspire de nouveau confiance, cliquez sur **Lever le verrouillage** dans le bandeau de
l'administration. Tidhold vous redemande d'abord votre mot de passe et votre second facteur. Vous pouvez aussi lancer :

```sh
tidholdctl lockdown --lift
```

Tout le monde peut de nouveau se connecter, et les liens publics remarchent. Les mots de passe d'application et les jetons
d'API restent révoqués : chacun en crée de nouveaux pour ses appareils et ses scripts dans **Votre compte**. Si des mots de passe ont pu fuiter,
demandez à chacun de changer le sien.

Le journal de sécurité note `lockdown-started` et `lockdown-lifted`, et chaque administrateur voit les deux dans son
activité. Le filtre fail2ban fourni ignore ces événements.

## Voir aussi

- [Installer, mettre à jour et revenir en arrière](installation.fr.md#autres-commandes) : toutes les commandes de
  `tidholdctl`.
- [Référence de configuration](../configuration.fr.md#urgence) : les fichiers de demande.
- [ADR 0040](../adr/0040-lockdown-and-administrator-recovery.md) : les raisons de ce fonctionnement.
