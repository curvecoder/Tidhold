# Administration : utilisateurs

[← Téléphone et application installable](15-phone-app.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : détails d'un utilisateur →](17-user-details.fr.md)

![L'onglet des utilisateurs avec ses repères numérotés](../images/screens/admin-users-annotated.fr.png)

Seuls les administrateurs voient l'entrée **Administration**, sous **Serveur** dans la barre latérale et dans le menu du compte. Pour y accéder, votre session doit avoir été
ouverte avec un second facteur : connectez-vous avec une clé d'accès ou avec votre application d'authentification.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Onglets | Utilisateurs, groupes, stockage, réseaux bloqués, réglages et diagnostic. |
| <kbd>2</kbd> | **Nom d'utilisateur** | Le nom de connexion du nouveau compte. Le nom affiché est facultatif. Cochez **Administrateur** pour lui donner ce rôle. |
| <kbd>3</kbd> | **Créer et obtenir un lien d'invitation** | Crée le compte et affiche son lien d'invitation. Envoyez ce lien à la personne : elle s'en sert pour choisir son mot de passe. |
| <kbd>4</kbd> | **Nouveau compte de service** | Crée le compte d'un programme, par exemple Home Assistant. Voir [Comptes de service](#comptes-de-service). |
| <kbd>5</kbd> | **Utilisateurs** | Tous les comptes, avec leur état, leur espace de stockage et leurs seconds facteurs. |
| <kbd>6</kbd> | Un utilisateur | Ouvre le panneau de détails du compte. Voir [Détails d'un utilisateur](17-user-details.fr.md). |
| <kbd>7</kbd> | **Comptes supprimés** | Les comptes supprimés dont les fichiers sont encore conservés. **Supprimer les fichiers** les efface définitivement, après confirmation. |

## États

| État | Signification |
|---|---|
| **Actif** | La personne peut se connecter. |
| **Invité** | La personne n'a pas encore choisi son mot de passe. |
| **Désactivé** | Le compte ne peut plus se connecter tant qu'il n'a pas été réactivé. |
| **Verrouillé jusqu'au** | Trop de mots de passe erronés ont été saisis. Le verrouillage prend fin de lui-même à la date indiquée. |

## Comptes de service

Un compte de service permet à un programme d'écrire dans la discussion. Par exemple, Home Assistant peut prévenir
quelqu'un que la porte d'entrée est restée ouverte.

Ce compte n'a qu'un nom : ni mot de passe, ni second facteur, ni fichiers. Il ne se connecte jamais à l'interface et ne
peut pas devenir administrateur. Dans le tableau, il porte la mention **Service**.

Ouvrez-le pour lui créer des jetons d'API, limités aux droits de la discussion. Chaque jeton ne s'affiche qu'une fois.
Les membres de la famille trouvent ce compte dans la discussion. Ils peuvent créer une discussion avec lui, ou l'ajouter
à une discussion de groupe. Il n'écrit nulle part ailleurs. La configuration de Home Assistant est décrite dans la page
[API](../api.fr.md#des-messages-envoyés-par-home-assistant).

## Remarques

- Le lien d'invitation ne sert qu'une fois et reste valable 7 jours. S'il a expiré, créez un lien de réinitialisation
  depuis le panneau de détails.
- Les fichiers d'un compte supprimé restent dans le dossier `deleted` de leur emplacement de stockage, jusqu'à ce que
  vous les supprimiez. Cette suppression est irréversible.
- Pour n'autoriser l'accès à l'administration que depuis certains réseaux, voir
  [Administration](../configuration.fr.md#administration) dans la référence de la configuration.

---

[← Téléphone et application installable](15-phone-app.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : détails d'un utilisateur →](17-user-details.fr.md)
