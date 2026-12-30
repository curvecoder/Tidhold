# Administration : détails d'un utilisateur

[← Administration : utilisateurs](16-admin-users.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : groupes →](18-groups.fr.md) · [English version](17-user-details.md)

![Le panneau de détails d'un utilisateur avec ses repères numérotés](../images/screens/user-details-annotated.fr.png)

Pour ouvrir ce panneau, cliquez sur un utilisateur dans le tableau des utilisateurs. Tidhold vous demande de confirmer
avant de changer son rôle, ses seconds facteurs ou l'état de son compte.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nommer administrateur** | Donne le rôle d'administrateur. Si la personne l'a déjà, le bouton devient **Retirer le rôle d'administrateur**. Dans les deux cas, elle garde son compte et ses fichiers. |
| <kbd>2</kbd> | **Créer un lien de réinitialisation** | Crée un lien à envoyer à la personne, pour qu'elle choisisse un nouveau mot de passe. Il ne sert qu'une fois et reste valable un jour. |
| <kbd>3</kbd> | **Limite de stockage** | La place que ce compte peut occuper, corbeille et envois inachevés compris. Choisissez aussi l'unité. Laissez le champ vide pour appliquer la limite par défaut, ou saisissez 0 pour n'en mettre aucune. |
| <kbd>4</kbd> | **Limite de requêtes** | Le nombre de requêtes que ce compte peut envoyer par période. Laissez le champ vide pour appliquer la limite générale. Une valeur plus basse que la limite générale ralentit aussi la synchronisation du compte. |
| <kbd>5</kbd> | **Enregistrer les limites** | Enregistre les deux limites. |
| <kbd>6</kbd> | **Sécurité** | Les seconds facteurs du compte. Si la personne a perdu son téléphone, cliquez sur **Réinitialiser les seconds facteurs** : son application d'authentification et ses clés d'accès sont supprimées. |
| <kbd>7</kbd> | **Jetons d'API** | Combien de jetons d'API possède le compte. Si la personne a perdu un ordinateur portable, par exemple, cliquez sur **Révoquer tous les jetons** . Les programmes qui les utilisent perdent leur accès. |
| <kbd>8</kbd> | **Désactiver le compte** | Déconnecte la personne immédiatement. Elle ne peut plus se connecter tant que vous n'avez pas réactivé le compte. |
| <kbd>9</kbd> | **Supprimer le compte** | Supprime immédiatement le compte, ses partages et ses liens publics. Ses fichiers restent dans **Comptes supprimés** jusqu'à ce que vous les supprimiez. Tidhold vous demande d'abord votre mot de passe et votre second facteur. |
| <kbd>10</kbd> | **Fermer le panneau** | Revient au tableau. Vous pouvez aussi appuyer sur <kbd>Échap</kbd>. |

Il doit toujours rester un administrateur actif. Vous ne pouvez donc pas retirer son rôle au dernier, ni le désactiver,
ni le supprimer : Tidhold refuse et vous dit pourquoi. Nommez d'abord un autre administrateur. Et personne ne peut faire
ces actions sur son propre compte.

Pour un [compte de service](16-admin-users.fr.md#comptes-de-service), le panneau est plus court. Vous y gérez ses jetons
d'API, avec **Créer un jeton d'API** et un bouton **Révoquer** à côté de chacun. Vous pouvez aussi désactiver ou
supprimer le compte.

Tous les comptes qui n'ont pas leur propre limite de stockage suivent la limite par défaut. Voir
[Quotas](../configuration.fr.md#quotas) dans la référence de la configuration.

---

[← Administration : utilisateurs](16-admin-users.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : groupes →](18-groups.fr.md)
