# Administration : utilisateurs

[← Téléphone et application installable](15-phone-app.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : détails d'un utilisateur →](17-user-details.fr.md) · [English version](16-admin-users.md)

![L'onglet des utilisateurs avec ses repères numérotés](../images/screens/admin-users-annotated.fr.png)

Seuls les administrateurs voient l'entrée **Administration**, dans le menu du compte et sous **Serveur** dans la barre
latérale. Pour l'ouvrir, connectez-vous avec une clé d'accès, ou avec le code de votre application d'authentification.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Onglets | Utilisateurs, groupes, stockage, réseaux bloqués, réseaux autorisés, réglages et diagnostic. |
| <kbd>2</kbd> | **Nom d'utilisateur** | Le nom avec lequel la personne se connectera. Le nom affiché est facultatif. Cochez **Administrateur** si elle doit le devenir. |
| <kbd>3</kbd> | **Créer et obtenir un lien d'invitation** | Crée le compte et affiche un lien d'invitation. Envoyez ce lien à la personne, qui l'ouvre pour choisir son mot de passe. |
| <kbd>4</kbd> | **Nouveau compte de service** | Crée un compte pour un programme, par exemple Home Assistant. Voir [Comptes de service](#comptes-de-service). |
| <kbd>5</kbd> | **Utilisateurs** | Tous les comptes, avec leur état, la place qu'ils occupent et leurs seconds facteurs. |
| <kbd>6</kbd> | Un utilisateur | Cliquez dessus pour gérer son compte. Voir [Détails d'un utilisateur](17-user-details.fr.md). |
| <kbd>7</kbd> | **Comptes supprimés** | Les comptes que vous avez supprimés, mais dont les fichiers sont encore là. **Supprimer les fichiers** les efface définitivement, après confirmation. Tidhold vous demande alors votre mot de passe et votre second facteur. |

## États

| État | Signification |
|---|---|
| **Actif** | La personne peut se connecter. |
| **Invité** | La personne n'a pas encore choisi son mot de passe. |
| **Désactivé** | La personne ne peut plus se connecter, jusqu'à ce que vous réactiviez le compte. |
| **Verrouillé jusqu'au** | Trop de mots de passe erronés. Le verrouillage prend fin tout seul à la date indiquée. |

## Comptes de service

Avec un compte de service, un programme peut écrire dans la discussion. Home Assistant peut par exemple prévenir
quelqu'un que la porte d'entrée est restée ouverte.

Ce compte n'a qu'un nom. Il n'a ni mot de passe, ni second facteur, ni fichiers. Il ne peut pas se connecter à
l'interface, ni devenir administrateur. Dans le tableau, il porte la mention **Service**.

Cliquez dessus pour lui créer des jetons d'API, qui n'ont que les droits de la discussion. Copiez chaque jeton tout de
suite : il ne s'affiche qu'une fois. Les utilisateurs peuvent ensuite créer une discussion avec le programme, ou
l'ajouter à une discussion de groupe. Il n'écrit nulle part ailleurs. La page
[API](../api.fr.md#envoyer-des-messages-depuis-home-assistant) explique comment régler Home Assistant.

## Remarques

- Le lien d'invitation ne sert qu'une fois et reste valable 7 jours. S'il a expiré, cliquez sur l'utilisateur et créez
  un lien de réinitialisation.
- Quand vous supprimez un compte, ses fichiers restent dans le dossier `deleted` de leur emplacement de stockage. Ils y
  restent tant que vous ne les effacez pas. Une fois effacés, vous ne pourrez plus les récupérer.
- Vous pouvez n'ouvrir l'administration que depuis certains réseaux. Voir
  [Administration](../configuration.fr.md#administration) dans la référence de la configuration.

---

[← Téléphone et application installable](15-phone-app.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : détails d'un utilisateur →](17-user-details.fr.md)
