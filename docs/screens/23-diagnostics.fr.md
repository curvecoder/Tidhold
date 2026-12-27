# Administration : diagnostic

[← Administration : réglages](22-settings.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [English version](23-diagnostics.md)

![L'onglet du diagnostic avec ses repères numérotés](../images/screens/diagnostics-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Informations | La version, l'heure de démarrage, la mémoire, l'environnement d'exécution, le dossier de données, le passage des requêtes par le proxy, les aperçus et les erreurs récentes. |
| <kbd>2</kbd> | **Contrôles** | Ce que le serveur vérifie : le dossier de données, la base de données, l'espace libre et les emplacements de stockage. |
| <kbd>3</kbd> | **Télécharger le rapport** | Enregistre ces informations dans un fichier. Il ne contient ni mot de passe ni jeton : vous pouvez le joindre à une demande d'aide. |
| <kbd>4</kbd> | **Actualiser** | Refait les contrôles. |
| <kbd>5</kbd> | **Notifications** | Où partent les alertes. Cliquez sur **Envoyer une notification de test** pour vérifier que chaque canal fonctionne. |

## Remarques

- La ligne **Proxy** indique si le serveur fait confiance au reverse proxy placé devant lui. Si elle signale un proxy
  non approuvé, Tidhold voit tous les visiteurs sous la même adresse et vous protège moins bien contre ceux qui essaient
  des mots de passe. Voir [Reverse proxy](../configuration.fr.md#reverse-proxy) dans la référence de la configuration.
- Une ligne **Dernière mise à jour** apparaît quand une mise à jour a échoué et que le serveur est revenu à la version
  précédente.
- Pour choisir les alertes et leurs canaux, voir [Diagnostic et notifications](../operations/notifications.fr.md).

---

[← Administration : réglages](22-settings.fr.md) · [Guide utilisateur](../user-guide.fr.md)
