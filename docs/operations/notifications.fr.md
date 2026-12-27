# Diagnostic et notifications

[Documentation](../README.fr.md) · [English version](notifications.md)

## Diagnostic

Quand quelque chose ne va pas, ouvrez d'abord **Administration > Diagnostic**. Vous y trouvez :

- la version, l'heure de démarrage, la mémoire utilisée, l'environnement d'exécution et le dossier de données ;
- le résultat de chaque contrôle de santé : `database`, `data-directory`, `free-space`, `storage-locations` (`Degraded`
  si un emplacement de stockage est injoignable ou presque plein) et `backup` (la dernière sauvegarde a échoué ou est
  trop ancienne, voir [Sauvegardes](backups.fr.md)) ;
- la dernière sauvegarde : sa date, sa taille et sa destination, ou la raison de son échec ;
- le chemin que suivent les requêtes. Avec « le proxy est approuvé », l'adresse du client est la vraie. Avec « un proxy
  envoie X-Forwarded-For mais n'est pas approuvé », il faut ajouter l'adresse du proxy à
  `Tidhold:ReverseProxy:KnownProxies` ;
- si les miniatures sont produites dans le bac à sable, et si les aperçus Office sont activés ;
- les erreurs récentes du journal et la dernière mise à jour qui a échoué.

Si vous demandez de l'aide, cliquez sur **Télécharger le rapport** et joignez le fichier à votre question. C'est un
fichier texte qui contient les mêmes informations, sans aucun mot de passe, aucun jeton ni aucun nom de fichier d'un
utilisateur.

## Alertes

Vous n'avez pas à surveiller cette page. Tidhold vous envoie une alerte quand :

- un contrôle de santé n'est plus `Healthy` ;
- plus de `ErrorThreshold` erreurs arrivent dans le journal pendant la durée `ErrorWindow` ;
- `tidholdctl` a annulé une mise à jour.

Tant que le problème dure, vous recevez un rappel, au plus une fois par intervalle `RepeatInterval`. Tous ces réglages
sont décrits dans [la référence de la configuration](../configuration.fr.md#notifications). Choisissez un ou plusieurs
canaux :

### ntfy

1. Dans l'application ntfy, abonnez-vous à un sujet dont le nom est difficile à deviner, par exemple `tidhold-3f9a1c`.
2. Dans `/etc/tidhold/tidhold.json`, ajoutez :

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

`Security` vaut `StartTls` par défaut, pour le port 587. Pour le port 465, utilisez `SslOnConnect`. Avec un mot de
passe, `None` est refusé.

### Webhook

Avec un webhook, Tidhold envoie chaque alerte au format JSON à l'adresse de votre choix : Home Assistant, n8n, Node-RED
ou un script que vous avez écrit (ADR 0042). Si vous préférez aller lire l'état du serveur à intervalles réguliers, voir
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

Votre programme reçoit une requête `POST` par alerte, avec un corps comme celui-là :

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

- `kind` donne le type du problème : `health`, `errors`, `update-failed` ou `test`. `key` distingue deux problèmes du
  même type, par exemple par le nom du contrôle.
- `severity` vaut `critical` pour un contrôle de santé en échec ou une mise à jour annulée, `warning` pour un contrôle
  dégradé ou des erreurs répétées, et `info` pour la notification de test.
- `title` et `message` sont dans la langue choisie dans `Notifications:Language`.
- `time` est l'heure d'envoi, en UTC.
- `server` dit quel serveur a envoyé l'alerte, si vous en avez plusieurs. C'est la valeur de `ServerName` ou, si ce
  réglage est vide, le nom de la machine.

Renseignez `SigningSecret` si votre programme doit être sûr que l'alerte vient de Tidhold. Chaque requête porte alors un
en-tête `X-Tidhold-Signature: sha256=<hex>`. Sa valeur est le HMAC-SHA256 du corps, avec votre secret comme clé, écrit
en hexadécimal minuscule. Recalculez cette valeur sur les octets reçus, avant de lire le JSON, et comparez les deux en
temps constant. Par exemple, en Python :

```python
import hashlib
import hmac


def is_from_tidhold(body: bytes, header: str, secret: str) -> bool:
    expected = "sha256=" + hmac.new(secret.encode(), body, hashlib.sha256).hexdigest()
    return hmac.compare_digest(expected, header)
```

Tidhold réessaie quand le récepteur ne répond pas dans le délai `AttemptTimeout`, ou quand il répond 408, 429 ou un code
5xx. Il attend `RetryDelay` entre deux essais et en fait `Attempts` au plus, dans la limite de temps fixée par
`SendTimeout`. Les valeurs par défaut laissent le temps de faire trois essais.

Toute autre réponse est un échec immédiat, y compris une redirection. Tidhold n'en suit jamais : une alerte ne peut donc
pas partir vers une adresse absente du fichier de réglages. Comme l'adresse d'un webhook contient souvent un secret, les
messages d'erreur ne citent que le nom d'hôte du récepteur.

La section `Webhook` ne se modifie que dans le fichier de réglages. La page **Administration > Réglages** l'affiche
seulement. Pour `SigningSecret`, elle dit s'il est renseigné, sans montrer sa valeur.

#### Home Assistant

1. Choisissez un identifiant de webhook impossible à deviner, par exemple le résultat de `openssl rand -hex 16`, et
   réglez `Url` sur `http://<home-assistant>:8123/api/webhook/<identifiant>`.
2. Ajoutez cette automatisation, dans `automations.yaml` ou dans le mode YAML de l'éditeur d'automatisations. Chaque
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

3. Dans **Administration > Diagnostic**, cliquez sur **Envoyer une notification de test**.

Home Assistant ne sait pas vérifier la signature : toute personne qui connaît l'identifiant du webhook peut lui envoyer
des alertes. Choisissez donc un identifiant impossible à deviner, et gardez `local_only: true`, qui refuse les appels
venus de l'extérieur de votre réseau local.

### Autoriser le service à joindre le canal

Le service ne peut joindre que les réseaux locaux. Si votre serveur ntfy, votre relais de messagerie ou votre récepteur
de webhook s'y trouve, comme Home Assistant, vous n'avez rien à autoriser. S'il est sur Internet, autorisez son
adresse :

```bash
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nIPAddressAllow=203.0.113.10\n' > /etc/systemd/system/tidhold.service.d/notifications.conf
systemctl daemon-reload
```

`IPAddressAllow` accepte des adresses, pas des noms. Trouvez celle du serveur avec `getent hosts ntfy.sh`, par exemple,
et pensez à la mettre à jour si elle change.

Redémarrez avec `systemctl restart tidhold`, puis cliquez sur **Envoyer une notification de test** dans
**Administration > Diagnostic**. Pour chaque canal, vous voyez « envoyée » ou la raison de l'échec.

## Notifications sur les appareils

Chaque utilisateur peut être prévenu sur son téléphone ou son ordinateur quand il reçoit un message de la discussion,
quand on partage un dossier avec lui, quand des fichiers arrivent dans un dossier partagé ou par un lien de dépôt
(ADR 0055). Il l'active sur chacun de ses appareils, dans **Votre compte > Notifications sur cet appareil**. Cela
fonctionne dans Chrome, Edge, Firefox et Safari. Sur iPhone et iPad, il faut iOS 16.4 ou une version plus récente, et
avoir ajouté Tidhold à l'écran d'accueil.

Avant cela, c'est à vous d'activer cette fonction sur le serveur. Donnez-lui une adresse de contact, à l'usage des
services de notification :

```json
"Tidhold": {
  "Push": { "Subject": "mailto:admin@example.org" }
}
```

Laissez ensuite le serveur joindre ces services. Ils sont sur Internet, à des adresses qui changent : la règle de la
partie précédente ne suffit donc pas. Vous avez deux possibilités. La plus simple est d'autoriser toutes les adresses :

```bash
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nIPAddressAllow=any\n' > /etc/systemd/system/tidhold.service.d/push.conf
systemctl daemon-reload
```

L'autre est de garder le service limité au réseau local, et de faire passer les notifications par un proxy HTTP qui a
accès à Internet, avec `"Push": { "Proxy": "http://192.168.1.2:3128" }`. Dans les deux cas, le serveur n'envoie de
requêtes qu'aux hôtes de `Push:AllowedServiceHosts`, quelle que soit l'adresse donnée par un navigateur.

Redémarrez avec `systemctl restart tidhold`, activez les notifications dans votre compte et cliquez sur
**Envoyer un test**.

Un appareil cesse de recevoir des notifications quand :

- son utilisateur se déconnecte sur ce navigateur ;
- son utilisateur se déconnecte partout ou change de mot de passe, ce qui fait oublier tous ses appareils. Un téléphone
  perdu n'affiche donc plus ses messages ;
- le service de notification ne le connaît plus, ou l'envoi a échoué `Push:MaximumFailures` fois de suite.

Les notifications passent par le service du navigateur (Google, Mozilla, Apple ou Microsoft), qui les transporte sans
pouvoir les lire. Le navigateur donne en effet au serveur une adresse chez ce service et deux clés. Le serveur chiffre
chaque notification avec ces clés (RFC 8291) et la signe avec la sienne (RFC 8292). Il crée sa clé la première fois et
la garde dans la base, protégée comme les autres secrets.

Seuls les membres d'une discussion qui n'ont aucune page de Tidhold ouverte sont prévenus d'un nouveau message. Le texte
est coupé à `Push:MessagePreviewLength` caractères. Avec `0`, la notification indique seulement qui a écrit.

## Résumés d'activité des utilisateurs

Chaque utilisateur a un écran **Activité**, où il voit :

- les fichiers et les dossiers partagés avec lui ;
- les fichiers que d'autres personnes ont ajoutés ou modifiés dans ce qu'il partage ;
- les fichiers reçus par ses liens de dépôt ;
- ses liens sur le point d'expirer.

Pour recevoir aussi un résumé des nouveautés, il indique une adresse e-mail, un sujet ntfy, ou les deux dans
**Votre compte > Notifications**. Le serveur envoie les résumés à chaque intervalle `Activity:DeliveryInterval` (cinq
minutes par défaut), un par canal, dans la langue du compte. Si aucun canal n'a pu transmettre un résumé, il part au
passage suivant. Quand un utilisateur n'a choisi aucun canal, ce qui se passe pendant ce temps ne lui sera jamais
envoyé, même s'il en choisit un plus tard.

C'est vous qui rendez ces canaux disponibles :

- **E-mail** : renseignez `Host` dans `Notifications:Email`, comme plus haut, et le champ apparaît. Quand un utilisateur
  enregistre une adresse, le serveur y envoie un code à six chiffres, et rien d'autre tant que l'utilisateur n'a pas
  saisi ce code dans le même écran. En attendant, les résumés continuent d'arriver à l'adresse confirmée précédemment.
  Un compte peut demander au plus `Activity:ConfirmationEmailsPerDay` codes par jour. Personne ne peut ainsi se servir
  du serveur pour remplir la boîte aux lettres d'un inconnu.
- **ntfy** : renseignez `Tidhold:Activity:NtfyServer`, et le champ apparaît. L'utilisateur ne saisit que le nom d'un
  sujet, composé de lettres, de chiffres, de `-` et de `_`. Comme il ne peut pas donner d'adresse, il ne peut pas amener
  le serveur à envoyer des requêtes ailleurs.

  ```json
  "Tidhold": {
    "Activity": { "NtfyServer": "https://ntfy.sh" }
  }
  ```

  **Sur un serveur ntfy public, toute personne qui connaît un sujet peut lire les notifications qui y sont envoyées.**
  Or un résumé cite des noms de dossiers et de personnes. Tidhold refuse donc les sujets de moins de
  `Activity:NtfyTopicMinimumLength` caractères (20 par défaut). Le bouton **Générer** en propose un au hasard, composé
  de lettres et de chiffres. Pour davantage de confidentialité, hébergez votre propre serveur ntfy avec un contrôle
  d'accès. Dans les deux cas, le service doit pouvoir joindre ce serveur, comme expliqué plus haut.

Un compte reçoit au plus `Activity:DigestsPerDay` résumés par jour et par canal. Si un canal échoue
`Activity:MaximumDeliveryAttempts` fois de suite, Tidhold abandonne les entrées qu'il n'a pas pu transmettre, et le note
une fois dans le journal.

`NtfyServer` ne se modifie que dans le fichier de réglages, pas dans **Administration > Réglages**. Les autres réglages
sont décrits dans [la référence de la configuration](../configuration.fr.md#activité).
