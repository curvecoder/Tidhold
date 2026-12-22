# Administration : détails d'un utilisateur

[← Administration : utilisateurs](16-admin-users.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : groupes →](18-groups.fr.md)

![Le panneau de détails d'un utilisateur avec ses repères numérotés](../images/screens/user-details-annotated.fr.png)

Le panneau s'ouvre quand vous sélectionnez un utilisateur dans le tableau des utilisateurs. Changer le rôle, les seconds
facteurs ou le statut du compte demande d'abord une confirmation.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nommer administrateur** | Donne le rôle d'administrateur. Sur un administrateur, **Retirer le rôle d'administrateur** le reprend. Le compte et ses fichiers sont gardés. |
| <kbd>2</kbd> | **Créer un lien de réinitialisation** | Crée un lien qui permet à la personne de choisir un nouveau mot de passe. Il ne fonctionne qu'une fois et reste valable un jour. |
| <kbd>3</kbd> | **Limite de stockage** | L'espace que ce compte peut utiliser, corbeille comprise, avec son unité. Vide suit la limite par défaut, 0 supprime la limite. |
| <kbd>4</kbd> | **Limite de requêtes** | Les requêtes que ce compte peut faire par fenêtre. Vide suit la limite globale. |
| <kbd>5</kbd> | **Enregistrer les limites** | Enregistre les deux limites. |
| <kbd>6</kbd> | **Sécurité** | Les seconds facteurs du compte. **Réinitialiser les seconds facteurs** retire son application d'authentification et ses passkeys, pour une personne qui a perdu son téléphone. |
| <kbd>7</kbd> | **Jetons d'API** | Le nombre de jetons d'API du compte. **Révoquer tous les jetons** arrête tous les programmes qui en utilisent un, par exemple après la perte d'un ordinateur portable. |
| <kbd>8</kbd> | **Désactiver le compte** | Termine les sessions aussitôt. La personne ne peut plus se connecter tant que le compte n'est pas réactivé. |
| <kbd>9</kbd> | **Supprimer le compte** | Supprime le compte. Les partages et les liens publics sont supprimés aussitôt. Les fichiers sont gardés sous **Comptes supprimés** jusqu'à ce que vous les supprimiez. |
| <kbd>10</kbd> | **Fermer le panneau** | Revient au tableau. La touche <kbd>Échap</kbd> fait la même chose. |

Le serveur garde toujours au moins un administrateur actif. Retirer le rôle, désactiver ou supprimer le dernier compte qui
le détient et n'est pas désactivé est refusé avec un message : nommez d'abord un autre compte administrateur. Personne ne
peut non plus faire ces actions sur son propre compte.

Le panneau d'un [compte de service](16-admin-users.fr.md#comptes-de-service) ne montre que ce qui le concerne : ses
jetons d'API, avec **Créer un jeton d'API** et **Révoquer** pour chacun, et les actions pour le désactiver ou le
supprimer.

La limite de stockage par défaut s'applique à chaque compte qui n'a pas de limite propre. Voir
[Quotas](../configuration.fr.md#quotas) dans la référence de la configuration.

---

[← Administration : utilisateurs](16-admin-users.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : groupes →](18-groups.fr.md)
