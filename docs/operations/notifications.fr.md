# Diagnostic et notifications

## Diagnostic

**Administration > Diagnostics** montre ce que voit le serveur :

- la version, l'heure de démarrage, la mémoire utilisée, l'environnement d'exécution et le dossier des données ;
- chaque contrôle de santé : `database`, `data-directory`, `free-space` et `storage-locations` (un emplacement de stockage
  injoignable ou presque plein apparaît en Degraded) ;
- comment les requêtes arrivent au serveur : `the proxy is trusted` signifie que l'adresse du client est la vraie.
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

`Security` vaut `StartTls` par défaut (port 587). Utilisez `SslOnConnect` pour le port 465. `None` est refusé quand un
mot de passe est réglé.

### Webhook

Le webhook envoie chaque alerte en JSON à l'adresse de votre choix : Home Assistant, n8n, Node-RED ou un script à vous
(ADR 0042). Pour lire l'état du serveur à intervalles réguliers, voir [L'état du serveur pour Home Assistant](../api.fr.md#létat-du-serveur-pour-home-assistant).

```json
"Tidhold": {
  "Notifications": {
    "Webhook": {
      "Url": "http://192.168.1.20:8123/api/webhook/tidhold-5b8e0c41d9a27f63",
      "SigningSecret": "un long texte aléatoire",
      "ServerName": "nas-salon"
    }
  }
}
```

Chaque alerte part dans une requête `POST` dont le corps ressemble à ceci :

```json
{
  "kind": "health",
  "key": "health:free-space",
  "severity": "warning",
  "title": "Tidhold: free-space is Degraded",
  "message": "120 MB left on the data disk.",
  "time": "2026-12-22T10:30:00Z",
  "server": "nas-salon"
}
```

- `kind` vaut `health`, `errors`, `update-failed` ou `test`. `key` précise le problème, par exemple avec le nom du
  contrôle, pour distinguer deux alertes du même type.
- `severity` vaut `critical` quand un contrôle de santé échoue ou qu'une mise à jour a été annulée, `warning` pour un
  contrôle dégradé ou des erreurs répétées, et `info` pour la notification de test.
- `title` et `message` sont rédigés dans la langue de `Notifications:Language`.
- `time` donne l'heure d'envoi, en UTC. `server` reprend `ServerName`, ou le nom de la machine s'il est vide. Un même
  récepteur peut ainsi reconnaître plusieurs serveurs.

Si `SigningSecret` est réglé, chaque requête porte un en-tête `X-Tidhold-Signature: sha256=<hex>`. C'est le HMAC-SHA256
du corps, calculé avec le secret comme clé et écrit en hexadécimal minuscule. Le récepteur le recalcule sur les octets
reçus, avant de lire le JSON, et compare les deux valeurs en temps constant. En Python :

```python
import hashlib
import hmac


def is_from_tidhold(body: bytes, header: str, secret: str) -> bool:
    expected = "sha256=" + hmac.new(secret.encode(), body, hashlib.sha256).hexdigest()
    return hmac.compare_digest(expected, header)
```

Si le récepteur ne répond pas dans le délai `AttemptTimeout`, ou s'il répond 408, 429 ou un code 5xx, Tidhold réessaie
après `RetryDelay`, jusqu'à `Attempts` essais. Toute autre réponse est un échec immédiat, redirection comprise. Tidhold
ne suit jamais une redirection, pour qu'une alerte n'arrive jamais à une adresse absente du fichier de réglages. Tous les
essais d'une même alerte restent de toute façon limités par `SendTimeout`. Avec les valeurs par défaut, trois essais y tiennent. Un message d'erreur ne cite que le nom d'hôte
du récepteur, car l'adresse d'un webhook contient souvent un secret.

La section `Webhook` ne se règle que dans le fichier de réglages. **Administration > Settings** l'affiche sans permettre
de la modifier, et indique seulement si `SigningSecret` est défini ou non.

#### Home Assistant

1. Choisissez un identifiant de webhook impossible à deviner, par exemple le résultat de `openssl rand -hex 16`, et
   réglez `Url` sur `http://<home-assistant>:8123/api/webhook/<identifiant>`.
2. Ajoutez cette automatisation dans `automations.yaml` ou dans le mode YAML de l'éditeur d'automatisations. Chaque
   alerte devient une notification dans Home Assistant, et les alertes critiques arrivent aussi sur votre téléphone :

   ```yaml
   alias: Alerte Tidhold
   trigger:
     - platform: webhook
       webhook_id: tidhold-5b8e0c41d9a27f63
       allowed_methods:
         - POST
       local_only: true
   action:
     - action: persistent_notification.create
       data:
         title: "{{ trigger.json.title }}"
         message: "{{ trigger.json.message }}"
         notification_id: "{{ trigger.json.server }}-{{ trigger.json.key }}"
     - if: "{{ trigger.json.severity == 'critical' }}"
       then:
         - action: notify.mobile_app_votre_telephone
           data:
             title: "{{ trigger.json.title }}"
             message: "{{ trigger.json.message }}"
   ```

3. Cliquez sur **Send a test notification** dans **Administration > Diagnostics**.

Home Assistant ne sait pas vérifier la signature lui-même. Gardez `local_only: true`, qui refuse les appels venus de
l'extérieur de votre réseau local, et un identifiant de webhook impossible à deviner : quiconque le connaît peut envoyer
des alertes.

### Laisser le service joindre le canal

Le service ne joint que les réseaux locaux. Pour joindre un serveur ntfy, un serveur de messagerie ou un récepteur de
webhook public, autorisez son adresse :

```bash
systemctl edit tidhold
```

```ini
[Service]
IPAddressAllow=203.0.113.10
```

`IPAddressAllow` prend des adresses, pas des noms : utilisez l'adresse du serveur (`getent hosts ntfy.sh`) et mettez-la à
jour si elle change. Un serveur ntfy, un relais de messagerie ou un récepteur de webhook comme Home Assistant installé
sur votre réseau local n'a besoin de rien.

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
