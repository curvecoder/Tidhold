# Diagnostic et notifications

## Diagnostic

La page **Administration > Diagnostic** montre ce que voit le serveur :

- la version, l'heure de démarrage, la mémoire utilisée, l'environnement d'exécution et le dossier de données ;
- le résultat de chaque contrôle de santé : `database`, `data-directory`, `free-space`, `storage-locations` (un
  emplacement de stockage injoignable ou presque plein apparaît à l'état `Degraded`) et `backup` (la dernière
  sauvegarde a échoué ou est trop ancienne, voir [Sauvegardes](backups.fr.md)) ;
- la dernière sauvegarde : sa date, sa taille et sa destination, ou la raison de son échec ;
- la façon dont les requêtes arrivent au serveur. Le message « le proxy est approuvé » signifie que l'adresse du client
  est la vraie. Le message « un proxy envoie X-Forwarded-For mais n'est pas approuvé » signifie que l'adresse du proxy
  manque dans `Tidhold:ReverseProxy:KnownProxies` ;
- si les miniatures sont produites dans le bac à sable, et si les aperçus Office sont activés ;
- les erreurs journalisées récemment et la dernière mise à jour qui a échoué.

Le bouton **Télécharger le rapport** enregistre ces mêmes informations dans un fichier texte. Ce fichier ne contient
aucun mot de passe, aucun jeton, ni aucun nom de fichier d'un utilisateur : vous pouvez le joindre à une question.

## Alertes

Tidhold envoie une alerte dans les cas suivants :

- un contrôle de santé n'est pas à l'état `Healthy` ;
- plus de `ErrorThreshold` erreurs sont journalisées pendant la durée `ErrorWindow` ;
- `tidholdctl` a annulé une mise à jour.

Tant que le problème persiste, la même alerte est renvoyée au plus une fois par intervalle `RepeatInterval`. Tous ces
réglages sont décrits dans [la référence de la configuration](../configuration.fr.md#notifications).

### ntfy

1. Choisissez un nom de sujet difficile à deviner, par exemple `tidhold-3f9a1c`, et abonnez-vous à ce sujet dans
   l'application ntfy.
2. Dans `/etc/tidhold/appsettings.Production.json`, ajoutez :

   ```json
   "Tidhold": {
     "Notifications": {
       "Ntfy": { "Url": "https://ntfy.sh/tidhold-3f9a1c" }
     }
   }
   ```

   Si le sujet est protégé, ajoutez `"AccessToken": "tk_..."`.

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

Par défaut, `Security` vaut `StartTls` (port 587). Pour le port 465, utilisez `SslOnConnect`. La valeur `None` est
refusée si un mot de passe est renseigné.

### Webhook

Le webhook envoie chaque alerte au format JSON à l'adresse de votre choix : Home Assistant, n8n, Node-RED ou un script
que vous avez écrit (ADR 0042). Si vous préférez interroger régulièrement l'état du serveur, voir
[L'état du serveur pour Home Assistant](../api.fr.md#létat-du-serveur-pour-home-assistant).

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

Chaque alerte est envoyée par une requête `POST` dont le corps ressemble à ceci :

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

- `kind` vaut `health`, `errors`, `update-failed` ou `test`. `key` précise ce qui distingue deux problèmes du même
  type, par exemple le nom du contrôle.
- `severity` vaut `critical` pour un contrôle de santé en échec ou une mise à jour annulée, `warning` pour un contrôle
  dégradé ou des erreurs répétées, et `info` pour la notification de test.
- `title` et `message` sont rédigés dans la langue choisie dans `Notifications:Language`.
- `time` est l'heure d'envoi, en UTC. `server` reprend `ServerName`, ou le nom de la machine si ce réglage est vide :
  un même récepteur peut ainsi distinguer plusieurs serveurs.

Si `SigningSecret` est renseigné, chaque requête porte un en-tête `X-Tidhold-Signature: sha256=<hex>`. Sa valeur est
le HMAC-SHA256 du corps de la requête, calculé avec le secret comme clé et écrit en hexadécimal minuscule. Le récepteur
recalcule cette valeur sur les octets reçus, avant de lire le JSON, et compare les deux en temps constant. Par exemple,
en Python :

```python
import hashlib
import hmac


def is_from_tidhold(body: bytes, header: str, secret: str) -> bool:
    expected = "sha256=" + hmac.new(secret.encode(), body, hashlib.sha256).hexdigest()
    return hmac.compare_digest(expected, header)
```

Si le récepteur ne répond pas dans le délai `AttemptTimeout`, ou s'il répond 408, 429 ou un code 5xx, Tidhold réessaie
après `RetryDelay`, dans la limite de `Attempts` essais. Toute autre réponse, y compris une redirection, est un échec
immédiat. Tidhold ne suit jamais une redirection : une alerte ne peut donc pas aboutir à une adresse absente du fichier
de réglages. L'ensemble des essais d'une même alerte reste limité par `SendTimeout`, et les valeurs par défaut
permettent trois essais dans ce délai. Un message d'erreur ne cite que le nom d'hôte du récepteur, car l'adresse d'un
webhook contient souvent un secret.

La section `Webhook` ne se règle que dans le fichier de réglages. La page **Administration > Réglages** l'affiche sans
permettre de la modifier, et indique seulement si `SigningSecret` est renseigné ou non.

#### Home Assistant

1. Choisissez un identifiant de webhook impossible à deviner, par exemple le résultat de `openssl rand -hex 16`, et
   réglez `Url` sur `http://<home-assistant>:8123/api/webhook/<identifiant>`.
2. Ajoutez l'automatisation suivante, dans `automations.yaml` ou dans le mode YAML de l'éditeur d'automatisations.
   Chaque alerte devient une notification dans Home Assistant, et les alertes critiques arrivent aussi sur votre
   téléphone :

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

3. Dans **Administration > Diagnostic**, cliquez sur **Envoyer une notification de test**.

Home Assistant ne sait pas vérifier lui-même la signature. Gardez donc `local_only: true`, qui refuse les appels venant
de l'extérieur de votre réseau local, et un identifiant de webhook impossible à deviner : toute personne qui le connaît
peut envoyer des alertes.

### Autoriser le service à joindre le canal

Le service ne peut joindre que les réseaux locaux. Pour qu'il puisse joindre un serveur ntfy, un serveur de messagerie
ou un récepteur de webhook public, autorisez l'adresse de ce serveur :

```bash
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nIPAddressAllow=203.0.113.10\n' > /etc/systemd/system/tidhold.service.d/notifications.conf
systemctl daemon-reload
```

`IPAddressAllow` accepte des adresses, pas des noms. Indiquez l'adresse du serveur (donnée par
`getent hosts ntfy.sh`), et mettez-la à jour si elle change. Rien n'est nécessaire pour un serveur ntfy, un relais de
messagerie ou un récepteur de webhook comme Home Assistant installé sur votre réseau local.

Redémarrez avec `systemctl restart tidhold`, puis cliquez sur **Envoyer une notification de test** dans
**Administration > Diagnostic**. Chaque canal affiche « envoyée » ou la raison de l'échec.

## Notifications sur les appareils

Chacun peut recevoir une notification sur son téléphone ou son ordinateur dans quatre cas : un message de la
discussion, un dossier partagé avec lui, des fichiers ajoutés dans un dossier partagé et des fichiers reçus par un lien
de dépôt (ADR 0055). Cette fonction marche dans Chrome, Edge, Firefox et Safari, ainsi que sur iPhone et iPad à partir
d'iOS 16.4, une fois Tidhold ajouté à l'écran d'accueil. Chacun l'active appareil par appareil dans **Votre compte >
Notifications sur cet appareil**.

Le navigateur transmet au serveur une adresse chez son service de notification (Google, Mozilla, Apple ou Microsoft) et
deux clés. Le serveur chiffre chaque notification avec ces clés (RFC 8291) et la signe avec sa propre clé (RFC 8292) : le
service de notification la transporte sans pouvoir la lire. Le serveur crée sa clé à la première utilisation et la
garde dans la base, protégée comme les autres secrets. Un message de la discussion n'est envoyé qu'aux membres qui n'ont
aucune page de Tidhold ouverte, et son texte est coupé à `Push:MessagePreviewLength` caractères. Avec `0`, la
notification indique seulement qui a écrit.

Pour les activer, donnez au serveur un contact que les services de notification peuvent utiliser, puis autorisez-le à
les joindre :

```json
"Tidhold": {
  "Push": { "Subject": "mailto:admin@example.org" }
}
```

Les services de notification sont sur Internet, à des adresses qui changent. Le service a donc besoin d'une règle
réseau plus large que celle de la partie précédente. Vous pouvez soit autoriser toutes les adresses :

```bash
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nIPAddressAllow=any\n' > /etc/systemd/system/tidhold.service.d/push.conf
systemctl daemon-reload
```

soit laisser le service limité au réseau local et faire passer les notifications par un proxy HTTP qui a accès à
Internet, avec `"Push": { "Proxy": "http://192.168.1.2:3128" }`. Dans les deux cas, le serveur n'envoie des requêtes qu'aux
hôtes de `Push:AllowedServiceHosts`, quelle que soit l'adresse fournie par un navigateur.

Redémarrez avec `systemctl restart tidhold`, activez les notifications dans votre compte et cliquez sur **Envoyer un
test**. Un appareil que le service de notification ne connaît plus, ou qui a échoué `Push:MaximumFailures` fois de suite,
est oublié. Se déconnecter désactive les notifications sur ce navigateur. Se déconnecter partout ou changer de mot de
passe fait oublier tous les appareils du compte : un téléphone perdu cesse d'afficher ses messages.

## Résumés d'activité des utilisateurs

Chaque utilisateur dispose d'un écran **Activité**, qui liste :

- les dossiers partagés avec lui ;
- les fichiers que d'autres personnes ont ajoutés dans ses dossiers partagés ;
- les fichiers reçus par ses liens de dépôt ;
- ses liens sur le point d'expirer.

Dans **Votre compte > Notifications**, il peut aussi indiquer une adresse e-mail, un sujet ntfy, ou les deux, pour
recevoir un résumé des nouvelles entrées. À chaque intervalle `Activity:DeliveryInterval` (cinq minutes par défaut), le
serveur envoie à chacun de ces utilisateurs un résumé par canal, dans la langue de son compte. Si aucun canal n'a pu
transmettre un résumé, il est renvoyé au passage suivant. Les entrées des utilisateurs qui n'ont choisi aucun canal ne
sont jamais envoyées par la suite.

- **E-mail** passe par le serveur de messagerie réglé plus haut dans `Notifications:Email`. Le champ n'apparaît qu'une
  fois `Host` renseigné. Quand un utilisateur enregistre une adresse, le serveur y envoie un code à six chiffres. Il
  n'envoie rien d'autre à cette adresse tant que l'utilisateur n'a pas saisi ce code dans le même écran. En attendant,
  l'adresse confirmée précédemment continue de recevoir les résumés. Un compte ne peut pas faire envoyer plus de
  `Activity:ConfirmationEmailsPerDay` codes par jour : personne ne peut ainsi se servir du serveur pour remplir la
  boîte aux lettres d'un inconnu.
- **ntfy** envoie les résumés à l'adresse `Tidhold:Activity:NtfyServer`, suivie du sujet de l'utilisateur. Les
  utilisateurs ne saisissent jamais d'adresse, seulement un nom de sujet composé de lettres, de chiffres, de `-` et de
  `_`. Personne ne peut donc amener le serveur à envoyer des requêtes ailleurs. Le champ n'apparaît qu'une fois ce
  réglage renseigné :

  ```json
  "Tidhold": {
    "Activity": { "NtfyServer": "https://ntfy.sh" }
  }
  ```

  **Sur un serveur ntfy public, toute personne qui connaît un sujet peut lire les notifications qui y sont envoyées.**
  Or un résumé cite des noms de dossiers et de personnes. Tidhold refuse donc les sujets de moins de
  `Activity:NtfyTopicMinimumLength` caractères (20 par défaut), et son bouton **Générer** remplit le champ avec un sujet
  aléatoire composé de lettres et de chiffres. Pour davantage de confidentialité, hébergez votre propre serveur ntfy
  avec un contrôle d'accès. Autorisez l'adresse de ce serveur dans le service, comme expliqué plus haut.

Chaque canal envoie au plus `Activity:DigestsPerDay` résumés par jour à un même compte. Quand un canal échoue
`Activity:MaximumDeliveryAttempts` fois de suite, les entrées qu'il n'a pas pu transmettre sont abandonnées, et le
journal le signale une fois.

`NtfyServer` ne peut pas être modifié dans **Administration > Réglages**. Les autres réglages sont décrits dans
[la référence de la configuration](../configuration.fr.md#activité).
