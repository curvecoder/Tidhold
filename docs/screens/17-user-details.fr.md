# Administration : détails d'un utilisateur

[← Administration : utilisateurs](16-admin-users.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : groupes →](18-groups.fr.md)

![Le panneau de détails d'un utilisateur avec ses repères numérotés](../images/screens/user-details-annotated.fr.png)

Ce panneau s'ouvre quand vous cliquez sur un utilisateur dans le tableau des utilisateurs. Toute modification du rôle,
des seconds facteurs ou de l'état du compte vous est d'abord soumise pour confirmation.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nommer administrateur** | Donne le rôle d'administrateur. Pour un administrateur, **Retirer le rôle d'administrateur** le lui retire. Le compte et ses fichiers sont conservés. |
| <kbd>2</kbd> | **Créer un lien de réinitialisation** | Crée un lien qui permet à la personne de choisir un nouveau mot de passe. Il ne sert qu'une fois et reste valable un jour. |
| <kbd>3</kbd> | **Limite de stockage** | L'espace que ce compte peut occuper, corbeille comprise, avec son unité. Laissé vide, le champ applique la limite par défaut. La valeur 0 supprime toute limite. |
| <kbd>4</kbd> | **Limite de requêtes** | Le nombre de requêtes que ce compte peut envoyer par période. Laissé vide, le champ applique la limite générale. |
| <kbd>5</kbd> | **Enregistrer les limites** | Enregistre les deux limites. |
| <kbd>6</kbd> | **Sécurité** | Les seconds facteurs du compte. Si la personne a perdu son téléphone, **Réinitialiser les seconds facteurs** supprime son application d'authentification et ses clés d'accès. |
| <kbd>7</kbd> | **Jetons d'API** | Le nombre de jetons d'API du compte. **Révoquer tous les jetons** coupe l'accès de tous les programmes qui en utilisent un, par exemple après la perte d'un ordinateur portable. |
| <kbd>8</kbd> | **Désactiver le compte** | Ferme immédiatement les sessions. La personne ne peut plus se connecter tant que le compte n'a pas été réactivé. |
| <kbd>9</kbd> | **Supprimer le compte** | Supprime le compte. Ses partages et ses liens publics sont supprimés immédiatement. Ses fichiers restent dans **Comptes supprimés** jusqu'à ce que vous les supprimiez. |
| <kbd>10</kbd> | **Fermer le panneau** | Revient au tableau. La touche <kbd>Échap</kbd> a le même effet. |

Le serveur conserve toujours au moins un administrateur actif. Il refuse, avec un message, de retirer le rôle au dernier
administrateur non désactivé, de le désactiver ou de le supprimer. Nommez d'abord un autre compte administrateur. Par
ailleurs, personne ne peut effectuer ces actions sur son propre compte.

Le panneau d'un [compte de service](16-admin-users.fr.md#comptes-de-service) ne montre que ce qui le concerne : ses
jetons d'API, avec **Créer un jeton d'API** et un bouton **Révoquer** pour chacun, ainsi que les actions pour le
désactiver ou le supprimer.

La limite de stockage par défaut s'applique à tous les comptes qui n'ont pas leur propre limite. Voir
[Quotas](../configuration.fr.md#quotas) dans la référence de la configuration.

---

[← Administration : utilisateurs](16-admin-users.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : groupes →](18-groups.fr.md)
