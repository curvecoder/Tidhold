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

## Résumés d'activité des utilisateurs

Chaque utilisateur a un écran **Activité** qui liste les dossiers partagés avec lui, les fichiers ajoutés par quelqu'un
d'autre dans ses dossiers partagés, les fichiers reçus par ses liens de dépôt et ses liens sur le point d'expirer. Dans
**Votre compte > Notifications**, un utilisateur peut aussi indiquer une adresse e-mail, un sujet ntfy, ou les deux, pour
recevoir un résumé des nouvelles entrées. Toutes les `Activity:DeliveryInterval` (cinq minutes par défaut), le serveur
envoie à chacun de ces utilisateurs un résumé par canal, dans la langue de son compte. Un résumé qu'aucun canal n'a pris
est réessayé à la tournée suivante. Les entrées des utilisateurs qui n'ont choisi aucun canal ne sont jamais envoyées
plus tard.

- **E-mail** passe par le serveur de messagerie réglé plus haut dans `Notifications:Email`. Le champ n'apparaît qu'une
  fois `Host` rempli. Quand un utilisateur enregistre une adresse, le serveur y envoie un code à six chiffres et n'y
  envoie rien d'autre tant que l'utilisateur n'a pas saisi ce code dans le même écran. L'adresse confirmée auparavant
  continue de recevoir les résumés en attendant. Un compte peut faire envoyer au plus `Activity:ConfirmationEmailsPerDay`
  codes par jour, pour que personne ne puisse se servir du serveur pour remplir la boîte d'un inconnu.
- **ntfy** envoie à `Tidhold:Activity:NtfyServer` suivi du sujet de l'utilisateur. Les utilisateurs ne donnent jamais
  d'adresse, seulement un nom de sujet fait de lettres, de chiffres, de `-` et de `_` : on ne peut pas faire envoyer de
  requêtes ailleurs au serveur. Le champ n'apparaît qu'une fois le réglage rempli :

  ```json
  "Tidhold": {
    "Activity": { "NtfyServer": "https://ntfy.sh" }
  }
  ```

  **Quiconque connaît un sujet sur un serveur ntfy public peut lire les notifications qui y sont envoyées**, et un résumé
  nomme des dossiers et des personnes. Tidhold refuse donc les sujets de moins de `Activity:NtfyTopicMinimumLength`
  caractères (20 par défaut), et son bouton **Générer** remplit un sujet aléatoire de lettres et de chiffres. Pour plus
  de confidentialité, faites tourner votre propre serveur ntfy avec contrôle d'accès. Autorisez l'adresse du serveur dans
  le service comme expliqué plus haut.

Chaque canal envoie au plus `Activity:DigestsPerDay` résumés par jour à un compte. Quand un canal échoue
`Activity:MaximumDeliveryAttempts` fois d'affilée, les entrées qu'il n'a pas pu livrer sont abandonnées et le journal le
signale une fois.

`NtfyServer` ne se change pas dans **Administration > Settings**. Les autres réglages sont dans
[la référence de configuration](../configuration.fr.md#activité).
