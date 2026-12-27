# Si le serveur a été compromis

[Documentation](../README.fr.md) · [English version](emergency.md)

Quelqu'un s'est peut-être introduit sur votre serveur Tidhold. Vous avez remarqué, par exemple :

- une connexion que vous ne reconnaissez pas dans le journal de sécurité ;
- un réglage modifié alors que personne n'y a touché ;
- un fichier partagé sans que personne ne l'ait fait ;
- un administrateur qui ne parvient plus à se connecter.

Verrouillez d'abord le serveur, vous chercherez ensuite. Il vous faut un accès shell en root et quelques minutes.

Les étapes, dans l'ordre :

1. [Verrouiller le serveur](#1-verrouiller-le-serveur), pour que seuls les administrateurs puissent encore se connecter.
2. [Comprendre ce qui s'est passé](#2-comprendre-ce-qui-sest-passé), avec le journal de sécurité et l'activité.
3. [Reprendre un compte administrateur](#3-reprendre-un-compte-administrateur), si vous avez perdu le vôtre ou si
   quelqu'un s'en est emparé.
4. [Lever le verrouillage](#4-lever-le-verrouillage), une fois le serveur assaini.

## 1. Verrouiller le serveur

```sh
tidholdctl lockdown
```

La commande redémarre le serveur. À partir de là :

- Seuls les administrateurs peuvent se connecter. Les autres voient un message qui leur dit que le serveur est
  temporairement fermé.
- Tout le monde est déconnecté, administrateurs compris. Une page déjà ouverte cesse de fonctionner dès sa prochaine
  requête.
- Les mots de passe d'application sont révoqués. Les clients WebDAV et les applications de téléphone ne synchronisent
  plus.
- Les jetons d'API sont révoqués, y compris ceux des administrateurs. Les scripts et Home Assistant perdent leur accès.
- Les liens d'invitation et de réinitialisation du mot de passe qui n'ont pas encore servi ne fonctionnent plus.
- Les liens publics et les liens de dépôt répondent comme s'ils n'existaient pas. Rien n'est supprimé : leurs
  propriétaires les voient marqués comme suspendus, et ils refonctionneront quand vous lèverez le verrouillage.

Le verrouillage dure jusqu'à ce que vous le leviez, même après un redémarrage ou une mise à jour.

Seul root peut verrouiller le serveur. La commande passe par un fichier de demande, que le serveur refuse si c'est un
lien, s'il n'appartient pas à root ou si d'autres comptes peuvent le modifier. La raison du refus se lit alors dans
`journalctl -u tidhold`.

## 2. Comprendre ce qui s'est passé

Connectez-vous avec un compte administrateur. En haut de l'administration, un bandeau rouge rappelle que le serveur est
verrouillé. Passez ensuite en revue :

- Le journal de sécurité, `logs/security.log`, dans le dossier de données (`/var/lib/tidhold` par défaut). Cherchez les
  événements `setting-changed` et `allowed-networks-changed`, et les connexions depuis des adresses inconnues. La page
  [fail2ban](fail2ban.fr.md) explique comment lire ce journal.
- La page **Activité**, qui montre les réglages et les listes de réseaux modifiés par d'autres administrateurs.
- **Administration > Utilisateurs**. Contrôlez qui est administrateur, et désactivez tout compte que vous ne
  reconnaissez pas.
- **Administration > Réseaux bloqués** et **Réseaux autorisés**, puis **Réglages**.
- Le serveur lui-même : `journalctl -u tidhold`, les comptes du système et le proxy placé devant Tidhold.

Si l'intrus a obtenu un shell sur le serveur, le verrouillage ne suffit pas. Réinstallez la machine à partir d'un
système sain, puis restaurez vos données depuis une sauvegarde faite avant l'intrusion (voir
[Durcir un serveur Tidhold](hardening.fr.md)).

## 3. Reprendre un compte administrateur

Un administrateur a perdu son mot de passe et ses seconds facteurs, ou quelqu'un d'autre utilise son compte ? Lancez :

```sh
tidholdctl recover-admin <nom-utilisateur>
```

La commande redémarre le serveur, puis remet le compte à zéro :

- il est déconnecté partout ;
- son mot de passe, son application d'authentification, ses clés d'accès, ses mots de passe d'application et ses jetons
  d'API sont supprimés ;
- il est réactivé s'il était désactivé.

Elle affiche enfin un lien à usage unique, valable 30 minutes (`Tidhold:Releases:RecoveryLinkLifetime`, un jour au
maximum) :

```
https://cloud.example.org/#/link/Q2hhbmdlIG1lIHRvIGEgcmVhbCB0b2tlbiwgcGxlYXNl
```

Ouvrez ce lien dans un navigateur, choisissez un nouveau mot de passe et connectez-vous. L'administration exige un
second facteur : configurez de nouveau une application d'authentification ou une clé d'accès dans **Votre compte**.

Si le lien commence par `/#/link/`, ajoutez devant l'adresse à laquelle vous ouvrez habituellement Tidhold. Pour
l'obtenir en entier la prochaine fois, renseignez `Tidhold:Releases:PublicAddress` dans `/etc/tidhold/tidholdctl.json`.

Si le compte n'est pas le vôtre, remettez ce lien en main propre : toute personne qui l'obtient peut prendre le compte.

Si le seul compte administrateur a disparu, donnez ce rôle à un autre compte avec `--make-administrator` :

```sh
tidholdctl recover-admin <nom-utilisateur> --make-administrator
```

Si le serveur ne peut pas le faire, par exemple parce qu'aucun compte ne porte ce nom, la commande vous le dit et ne
modifie rien. La raison se trouve dans `journalctl -u tidhold`.

La reprise laisse des traces. Les autres administrateurs la voient dans leur activité, et le journal de sécurité note
`admin-recovery-requested`, puis `admin-recovery-used`.

## 4. Lever le verrouillage

Quand le serveur est de nouveau sain, cliquez sur **Lever le verrouillage** dans le bandeau de l'administration. Tidhold
vous redemande votre mot de passe et votre second facteur. Vous pouvez aussi lancer cette commande :

```sh
tidholdctl lockdown --lift
```

Tout le monde peut de nouveau se connecter, et les liens publics refonctionnent. Les mots de passe d'application et les
jetons d'API, eux, restent révoqués. Chacun doit en créer de nouveaux pour ses appareils et ses scripts, dans
**Votre compte**. Si des mots de passe ont pu être divulgués, demandez à chacun de changer le sien.

Le journal de sécurité note `lockdown-started` et `lockdown-lifted`, et chaque administrateur voit ces deux événements
dans son activité. Le filtre fail2ban fourni les ignore.

## Voir aussi

- [Installer, mettre à jour et revenir en arrière](installation.fr.md#autres-commandes) : toutes les commandes de
  `tidholdctl`.
- [Référence de la configuration](../configuration.fr.md#urgence) : les fichiers de demande.
- [ADR 0040](../adr/0040-lockdown-and-administrator-recovery.md) (en anglais) : pourquoi le verrouillage et la reprise
  fonctionnent ainsi.
