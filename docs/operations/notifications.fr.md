# Diagnostic et notifications

## Diagnostic

**Administration > Diagnostics** montre ce que voit le serveur :

- la version, l'heure de démarrage, la mémoire utilisée, l'environnement d'exécution et le dossier des données ;
- chaque contrôle de santé : `database`, `data-directory`, `free-space` et `storage-locations` (un emplacement de stockage
  injoignable ou presque plein apparaît en Degraded) ;
- comment les requêtes arrivent au serveur : `the proxy is trusted` signifie que l'adresse du client est la vraie ;
  `a proxy sends X-Forwarded-For but is not trusted` signifie qu'il manque l'adresse du proxy dans
  `Tidhold:ReverseProxy:KnownProxies` ;
- si les miniatures sont faites dans le bac à sable et si les aperçus Office sont activés ;
- les erreurs journalisées récemment et la dernière mise à jour ratée.

**Download report** enregistre ces mêmes informations dans un fichier texte. Il ne contient ni mot de passe, ni jeton, ni
nom de fichier d'un utilisateur : vous pouvez le joindre à une question.

## Alertes

Tidhold envoie une alerte quand un contrôle de santé n'est pas Healthy, quand plus de `ErrorThreshold` erreurs sont
journalisées pendant `ErrorWindow`, et quand `tidholdctl` a annulé une mise à jour. La même alerte est renvoyée au plus
toutes les `RepeatInterval` tant que son problème dure. Tous les réglages sont dans
[la référence de configuration](../configuration.fr.md#notifications).

### ntfy

1. Choisissez un nom de sujet difficile à deviner, par exemple `tidhold-3f9a1c`, et abonnez-vous-y dans l'application ntfy.
2. Dans `/etc/tidhold/appsettings.Production.json` :

   ```json
   "Tidhold": {
     "Notifications": {
       "Ntfy": { "Url": "https://ntfy.sh/tidhold-3f9a1c" }
     }
   }
   ```

   Pour un sujet protégé, ajoutez `"AccessToken": "tk_..."`.

### E-mail

```json
"Tidhold": {
  "Notifications": {
    "Email": {
      "Host": "smtp.example.org",
      "Port": 587,
      "UserName": "alertes@example.org",
      "Password": "...",
      "From": "alertes@example.org",
      "To": ["vous@example.org"]
    }
  }
}
```

`Security` vaut `StartTls` par défaut (port 587) ; utilisez `SslOnConnect` pour le port 465. `None` est refusé quand un
mot de passe est réglé.

### Laisser le service joindre le canal

Le service ne joint que les réseaux locaux. Pour joindre un serveur ntfy ou de messagerie public, autorisez son adresse :

```bash
systemctl edit tidhold
```

```ini
[Service]
IPAddressAllow=203.0.113.10
```

`IPAddressAllow` prend des adresses, pas des noms : utilisez l'adresse du serveur (`getent hosts ntfy.sh`) et mettez-la à
jour si elle change. Un relais ntfy ou de messagerie sur votre réseau local n'a besoin de rien.

Redémarrez avec `systemctl restart tidhold`, puis cliquez sur **Send a test notification** dans
**Administration > Diagnostics**. Chaque canal répond `sent` ou la raison de l'échec.
