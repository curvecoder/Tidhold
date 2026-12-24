# Si le serveur a été compromis

Suivez ce guide si vous pensez que quelqu'un s'est introduit sur votre serveur Tidhold. Par exemple :

- le journal de sécurité montre une connexion que vous ne reconnaissez pas ;
- un réglage a changé alors que personne n'y a touché ;
- un fichier a été partagé sans que personne ne l'ait fait ;
- un administrateur ne parvient plus à se connecter.

Il vous faut un accès shell au serveur, en root, et quelques minutes.

Voici les étapes, dans l'ordre :

1. [Verrouiller le serveur](#1-verrouiller-le-serveur) : seuls les administrateurs peuvent encore se connecter.
2. [Comprendre ce qui s'est passé](#2-comprendre-ce-qui-sest-passé) à l'aide du journal de sécurité et de l'activité.
3. [Reprendre un compte administrateur](#3-reprendre-un-compte-administrateur) si vous avez perdu le vôtre ou si
   quelqu'un s'en est emparé.
4. [Lever le verrouillage](#4-lever-le-verrouillage) une fois le serveur assaini.

## 1. Verrouiller le serveur

```sh
tidholdctl lockdown
```

La commande redémarre le serveur. Une fois qu'il a redémarré :

- Tout le monde est déconnecté, administrateurs compris. Chaque session prend fin à sa prochaine requête.
- Les mots de passe d'application sont révoqués : les clients WebDAV et les applications de téléphone cessent de
  synchroniser.
- Les jetons d'API sont révoqués, y compris ceux des administrateurs : les scripts et Home Assistant perdent leur
  accès.
- Les liens d'invitation et de réinitialisation du mot de passe qui n'ont pas encore servi ne fonctionnent plus.
- Les liens publics et les liens de dépôt répondent comme s'ils n'existaient pas. Ils ne sont pas supprimés et
  fonctionneront de nouveau une fois le verrouillage levé. Leurs propriétaires les voient marqués comme suspendus.
- Seuls les administrateurs peuvent se connecter. Les autres personnes voient un message indiquant que le serveur est
  temporairement fermé.

Le verrouillage est conservé après un redémarrage ou une mise à jour. Il dure jusqu'à ce que vous le leviez.

Le serveur n'accepte cette demande que de root. Il refuse un fichier de demande qui est un lien, qui n'appartient pas à
root ou que d'autres comptes peuvent modifier. `journalctl -u tidhold` indique alors la raison du refus.

## 2. Comprendre ce qui s'est passé

Connectez-vous avec un compte administrateur. Un bandeau rouge, en haut de l'administration, rappelle que le serveur
est verrouillé.

- Lisez le journal de sécurité, `logs/security.log`, dans le dossier de données (`/var/lib/tidhold` par défaut).
  Cherchez les événements `setting-changed` et `allowed-networks-changed`, ainsi que les connexions depuis des
  adresses inconnues. Le format du journal est décrit dans [fail2ban](fail2ban.fr.md).
- Consultez la page **Activité**. Elle montre les réglages et les listes de réseaux que d'autres administrateurs ont
  modifiés.
- Dans **Administration > Utilisateurs**, vérifiez la liste des administrateurs et désactivez tout compte que vous ne
  reconnaissez pas.
- Vérifiez **Administration > Réseaux bloqués** et **Réseaux autorisés**, puis **Réglages**.
- Examinez aussi le serveur lui-même : `journalctl -u tidhold`, les comptes du système et le proxy placé devant
  Tidhold.

Si l'intrus a obtenu un shell sur le serveur, le verrouillage ne suffit pas. Réinstallez le serveur à partir d'un
système sain, puis restaurez vos données depuis une sauvegarde antérieure à l'intrusion (voir
[Durcir un serveur Tidhold](hardening.fr.md)).

## 3. Reprendre un compte administrateur

Utilisez cette commande si un administrateur a perdu son mot de passe et ses seconds facteurs, ou si quelqu'un d'autre
s'est emparé de son compte :

```sh
tidholdctl recover-admin <nom-utilisateur>
```

La commande redémarre le serveur. Ensuite :

- le compte est déconnecté partout ;
- son mot de passe, son application d'authentification, ses clés d'accès, ses mots de passe d'application et ses
  jetons d'API sont supprimés ;
- s'il était désactivé, il est réactivé.

La commande affiche un lien à usage unique, valable 30 minutes (`Tidhold:Releases:RecoveryLinkLifetime`, un jour au
maximum) :

```
https://cloud.example.org/#/link/Q2hhbmdlIG1lIHRvIGEgcmVhbCB0b2tlbiwgcGxlYXNl
```

Si `Tidhold:Releases:PublicAddress` n'est pas renseigné dans `/etc/tidhold/tidholdctl.json`, le lien commence par
`/#/link/`. Ajoutez devant l'adresse à laquelle vous ouvrez habituellement Tidhold. Ouvrez le lien dans un navigateur,
choisissez un nouveau mot de passe et connectez-vous. Comme l'administration exige un second facteur, configurez de
nouveau l'application d'authentification ou une clé d'accès dans **Votre compte**.

Ne remettez ce lien qu'en main propre : toute personne qui l'obtient peut prendre le compte.

Pour donner le rôle d'administrateur à un compte qui ne l'a pas, par exemple si le seul compte administrateur a
disparu, ajoutez `--make-administrator` :

```sh
tidholdctl recover-admin <nom-utilisateur> --make-administrator
```

Si le serveur ne peut pas appliquer la demande, par exemple parce qu'aucun compte ne porte ce nom, la commande vous le
signale et la raison figure dans `journalctl -u tidhold`. Dans ce cas, rien n'est modifié.

Les autres administrateurs voient la reprise du compte dans leur activité, et le journal de sécurité enregistre
`admin-recovery-requested` puis `admin-recovery-used`.

## 4. Lever le verrouillage

Quand le serveur vous inspire de nouveau confiance, cliquez sur **Lever le verrouillage** dans le bandeau de
l'administration. Tidhold vous redemande d'abord votre mot de passe et votre second facteur. Vous pouvez aussi lancer
cette commande :

```sh
tidholdctl lockdown --lift
```

Tout le monde peut de nouveau se connecter, et les liens publics fonctionnent de nouveau. En revanche, les mots de passe
d'application et les jetons d'API restent révoqués : chacun doit en créer de nouveaux pour ses appareils et ses scripts,
dans **Votre compte**. Si vous pensez que des mots de passe ont été divulgués, demandez à chacun de changer le sien.

Le journal de sécurité enregistre `lockdown-started` et `lockdown-lifted`, et chaque administrateur voit ces deux
événements dans son activité. Le filtre fail2ban fourni les ignore.

## Voir aussi

- [Installer, mettre à jour et revenir en arrière](installation.fr.md#autres-commandes) : toutes les commandes de
  `tidholdctl`.
- [Référence de la configuration](../configuration.fr.md#urgence) : les fichiers de demande.
- [ADR 0040](../adr/0040-lockdown-and-administrator-recovery.md) (en anglais) : les raisons de ce fonctionnement.
