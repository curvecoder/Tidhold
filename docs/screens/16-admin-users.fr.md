# Administration : utilisateurs

[← Téléphone et application installable](15-phone-app.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : détails d'un utilisateur →](17-user-details.fr.md)

![L'onglet des utilisateurs avec ses repères numérotés](../images/screens/admin-users-annotated.fr.png)

L'entrée **Administration** du menu n'est affichée qu'aux administrateurs. Elle demande une session ouverte avec un
second facteur : connectez-vous avec une passkey ou votre application d'authentification.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Onglets | Utilisateurs, groupes, stockage, réseaux bloqués, réglages et diagnostic. |
| <kbd>2</kbd> | **Nom d'utilisateur** | Le nom de connexion d'un nouveau compte. Le nom affiché est facultatif. Cochez **Administrateur** pour en faire un administrateur. |
| <kbd>3</kbd> | **Créer et obtenir un lien d'invitation** | Crée le compte et affiche son lien d'invitation. Envoyez-le à la personne, qui choisit un mot de passe avec. |
| <kbd>4</kbd> | **Utilisateurs** | Tous les comptes, avec leur statut, leur stockage et leurs seconds facteurs. |
| <kbd>5</kbd> | Un utilisateur | Ouvre le panneau de détails du compte. Voir [Détails d'un utilisateur](17-user-details.fr.md). |
| <kbd>6</kbd> | **Comptes supprimés** | Les comptes supprimés dont les fichiers sont encore gardés. **Supprimer les fichiers** les supprime définitivement, après une confirmation. |

## Statuts

| Statut | Sens |
|---|---|
| **Actif** | La personne peut se connecter. |
| **Invité** | La personne n'a pas encore choisi de mot de passe. |
| **Désactivé** | Le compte ne peut pas se connecter tant qu'il n'est pas réactivé. |
| **Verrouillé jusqu'au** | Trop de mots de passe erronés. Le verrouillage se termine de lui-même. |

## Remarques

- Le lien d'invitation ne fonctionne qu'une fois et reste valable 7 jours. S'il expire, créez un lien de
  réinitialisation depuis le panneau de détails.
- Les fichiers d'un compte supprimé restent dans le dossier `deleted` de leur emplacement de stockage jusqu'à ce que
  vous les supprimiez. Les supprimer ne peut pas être annulé.
- Pour n'ouvrir l'administration que depuis certains réseaux, voir
  [Administration](../configuration.fr.md#administration) dans la référence de la configuration.

---

[← Téléphone et application installable](15-phone-app.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : détails d'un utilisateur →](17-user-details.fr.md)
