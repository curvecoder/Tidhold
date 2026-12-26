# API

[English version](api.md)

Avec l'API de Tidhold, un script peut lire et envoyer vos fichiers, et Home Assistant peut afficher l'état du serveur ou
écrire dans une conversation. Le script prouve son identité avec un jeton d'API, que vous créez dans votre compte. Il
appelle ensuite les routes situées sous `/api/v1/`. L'ADR 0041 explique les choix faits pour cette API.

## Créer un jeton

1. Cliquez sur votre nom, en haut à droite, pour ouvrir la page de votre compte. Allez dans la partie **Jetons d'API**.
2. Donnez au jeton un nom qui dit où il sert, par exemple « Script de sauvegarde ».
3. Ne cochez que les droits dont le script a besoin (voir le tableau plus bas).
4. Choisissez sa durée de vie en jours. Un jeton expire toujours : par défaut, au bout de 365 jours au plus.
5. Si le script part toujours du même endroit, indiquez ses réseaux, un par ligne, en notation CIDR, par exemple
   `192.168.1.0/24`. Le jeton sera refusé partout ailleurs.
6. Saisissez votre mot de passe, et votre second facteur si vous en avez un, puis cliquez sur **Créer un jeton d'API**.

Copiez le jeton aussitôt, dans le script ou dans un gestionnaire de mots de passe : il ne s'affiche qu'une seule fois.
Tidhold n'en garde qu'une empreinte et ne peut pas vous le redonner. Si vous le perdez, révoquez-le et créez-en un
autre.

Un jeton commence par `tdh_abcdefghijklmnop_`, suivi de 52 autres caractères. Protégez-le comme un mot de passe.

## Droits

| Droit | Ce qu'il permet |
|-------|-----------------|
| `files:read` | Lister, rechercher et télécharger les fichiers, les archives, les miniatures, les aperçus et les versions. |
| `files:write` | Créer des dossiers, envoyer, déplacer et supprimer des fichiers. |
| `shares:read` | Lister les partages que vous avez créés, ceux que vous avez reçus, et vos liens publics. |
| `chat:read` | Lister vos conversations et lire leurs messages. |
| `chat:write` | Envoyer des messages, marquer une conversation comme lue et commencer une conversation. |
| `status:read` | Lire l'état du serveur. Réservé aux administrateurs, et seul droit possible sur son jeton. |

Certaines choses ne se font que dans l'interface, avec une connexion à deux facteurs. Aucun jeton n'ouvre
l'administration, la corbeille, la connexion, ni la sécurité d'un compte (mot de passe, seconds facteurs, clés d'accès,
mots de passe d'application, jetons).

## Appeler l'API

Placez le jeton dans l'en-tête `Authorization`, et appelez une route située sous `/api/v1/` :

```bash
TOKEN='tdh_...'
curl -H "Authorization: Bearer $TOKEN" 'https://cloud.example.org/api/v1/files/list?path=Photos'
```

Pour créer un dossier :

```bash
curl -X POST -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"path":"Photos/2026"}' https://cloud.example.org/api/v1/files/folders
```

Pour envoyer un fichier, puis le télécharger :

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" --data-binary @rapport.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/rapport.pdf'
curl -H "Authorization: Bearer $TOKEN" -o rapport.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/rapport.pdf'
```

Deux scripts peuvent modifier le même fichier. Pour ne pas écraser le travail de l'autre, servez-vous de l'en-tête
`ETag` que le serveur joint à chaque téléchargement, et qui change dès que le fichier change. Renvoyez cette étiquette
dans `If-Match`, avec `overwrite=true`. Si le fichier a changé entre-temps, le serveur répond `412` et garde la version
la plus récente. Avec `If-None-Match: *`, il refuse de remplacer un fichier qui existe déjà.

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" -H 'If-Match: "8de3f2a1b4c5d6e-1a2b"' --data-binary @rapport.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/rapport.pdf&overwrite=true'
```

Ne mettez jamais un jeton dans une adresse. Les adresses restent dans les journaux et dans l'historique des navigateurs.

En cas de refus, le code de la réponse vous dit pourquoi :

| Réponse | Signification |
|---------|---------------|
| `401` | Le jeton est inconnu, expiré ou révoqué, son compte est désactivé, ou la requête vient d'un réseau qu'il n'autorise pas. Chaque refus compte comme un échec de connexion pour votre adresse. Après trop d'échecs, l'adresse est bloquée un moment. |
| `403` | Il manque au jeton le droit que demande cette route, ou la route n'accepte pas les jetons. |
| `400` | Le jeton a été envoyé hors de `/api/v1/`, ou en même temps qu'un cookie de session. |
| `412` | Le fichier a changé depuis votre lecture, ou il existe déjà alors que la requête portait `If-None-Match: *`. Rien n'a été écrit. |
| `429` | Ce compte envoie trop de requêtes. Attendez, puis réessayez. |

Les erreurs `400`, `401`, `403`, `404`, `413` et `429` ont toutes la même forme JSON, `ProblemDetails`, et le document
OpenAPI les indique pour chaque route. Le serveur les envoie en `application/problem+json`, selon la RFC 9457. Vous y
trouvez `type`, `title`, `status`, `detail`, `instance` et, quand une saisie est invalide, `errors`. Avec une réponse
`429`, l'en-tête `Retry-After` indique le nombre de secondes à attendre.

Les réseaux autorisés du serveur valent aussi pour les jetons. Quand vous verrouillez le serveur, tous les jetons sont
révoqués.

## La description de l'API

Le document OpenAPI décrit les routes de `/api/v1/`, leurs paramètres et leurs réponses. Lisez-le sans vous connecter à
l'adresse `https://<votre domaine>/api/v1/openapi.json`, ou prenez la copie du dépôt,
[api/openapi-v1.json](api/openapi-v1.json).

Un script écrit aujourd'hui continuera de fonctionner. Sous `/api/v1/`, des routes et des champs peuvent s'ajouter, mais
aucun n'est supprimé ni modifié. Un test y veille : il compare le document servi à la copie du dépôt (ADR 0054).

## L'état du serveur pour Home Assistant

Pour suivre le serveur depuis Home Assistant, créez avec un compte administrateur un jeton de supervision, c'est-à-dire
un jeton qui n'a que le droit `status:read`. Il ne sait faire qu'une chose : lire `GET /api/v1/status`. Il ne fonctionne
que depuis les réseaux autorisés pour l'administration.

```json
{
  "version": "1.8.0",
  "status": "Healthy",
  "startedAt": "2026-12-22T06:00:00+00:00",
  "uptimeSeconds": 16200,
  "checks": [{ "name": "database", "status": "Healthy", "description": "..." }],
  "dataDisk": { "name": "data", "reachable": true, "freeBytes": 412000000000, "totalBytes": 1000000000000, "usedBytes": 588000000000 },
  "storageLocations": [{ "name": "Archive", "reachable": true, "freeBytes": 812000000000, "totalBytes": 2000000000000, "usedBytes": 1188000000000 }],
  "accounts": { "people": 5, "active": 4, "serviceAccounts": 1 },
  "alerts": [{ "key": "health:free-space", "title": "...", "severity": "warning", "since": "2026-12-22T08:00:00+00:00" }],
  "backup": { "finishedAt": "2026-12-22T03:41:00+00:00", "result": "succeeded", "lastSuccessAt": "2026-12-22T03:41:00+00:00", "sizeBytes": 588000000000, "copy": "20261222-033000" }
}
```

- `status` vaut `Healthy`, `Degraded` ou `Unhealthy`.
- `alerts` contient les alertes déjà envoyées dont le problème dure encore.
- `backup` décrit la dernière exécution de `tidholdctl backup`. Il vaut `null` tant qu'il n'y en a pas eu. Son champ
  `result` vaut `succeeded`, `failed` ou `check-failed`, et `lastSuccessAt` donne la fin de la dernière copie qui a
  passé sa vérification. Pour savoir où vont les copies, il faut ouvrir l'administration. Voir
  [Sauvegardes](operations/backups.fr.md).

Dans Home Assistant, placez le jeton dans `secrets.yaml` :

```yaml
tidhold_status_token: "Bearer tdh_..."
```

Ajoutez ensuite un capteur RESTful dans `configuration.yaml` :

```yaml
rest:
  - resource: https://cloud.example.org/api/v1/status
    scan_interval: 300
    headers:
      Authorization: !secret tidhold_status_token
    sensor:
      - name: "Tidhold status"
        value_template: "{{ value_json.status }}"
      - name: "Tidhold free space"
        value_template: "{{ (value_json.dataDisk.freeBytes / 1000000000) | round(1) }}"
        unit_of_measurement: "GB"
      - name: "Tidhold alerts"
        value_template: "{{ value_json.alerts | count }}"
      - name: "Tidhold last backup"
        value_template: "{{ value_json.backup.lastSuccessAt if value_json.backup else 'never' }}"
```

Home Assistant lit ainsi l'état du serveur toutes les cinq minutes. Pour être prévenu tout de suite, envoyez-lui les
alertes par webhook, comme l'explique [Diagnostic et notifications](operations/notifications.fr.md).

## Envoyer des messages depuis Home Assistant

Home Assistant peut aussi écrire dans la discussion. Il lui faut un compte de service, qui n'a aucun accès aux fichiers.

1. Dans **Administration > Utilisateurs**, créez un compte de service, par exemple « Home Assistant ».
2. Ouvrez ce compte et créez un jeton avec le droit `chat:write`. Ajoutez `chat:read` si Home Assistant doit retrouver
   ses conversations. Copiez le jeton.
3. Demandez à la personne à prévenir d'ouvrir une conversation avec « Home Assistant » dans Tidhold, ou de l'ajouter à
   une conversation de groupe. Un compte de service n'écrit que là où on l'a invité : il ne peut ni commencer une
   conversation, ni inviter quelqu'un. La personne qui a commencé la conversation peut l'en retirer.
4. Avec le droit `chat:read`, retrouvez l'identifiant de la conversation :

   ```bash
   curl -H "Authorization: Bearer $TOKEN" https://cloud.example.org/api/v1/chat/conversations
   ```

Dans Home Assistant, ajoutez le jeton à `secrets.yaml` (`tidhold_chat_token: "Bearer tdh_..."`), puis une commande REST
à `configuration.yaml` :

```yaml
rest_command:
  tidhold_message:
    url: "https://cloud.example.org/api/v1/chat/conversations/{{ conversation }}/messages"
    method: post
    headers:
      Authorization: !secret tidhold_chat_token
    content_type: "application/json"
    payload: '{"text": {{ message | tojson }}}'
```

Vos automatisations peuvent maintenant envoyer un message :

```yaml
actions:
  - action: rest_command.tidhold_message
    data:
      conversation: "3f2c9a4e-0b1d-4c7e-9a55-1d2e3f4a5b6c"
      message: "La porte d'entrée est ouverte depuis dix minutes."
```

## Révoquer un jeton

Quand un jeton ne vous sert plus, révoquez-le dans la partie **Jetons d'API** de votre compte. Un administrateur voit
combien de jetons possède chaque compte, dans son panneau de détails. Il peut les révoquer tous d'un coup, par exemple
si un ordinateur portable a été perdu.

Tous les jetons d'un compte sont aussi révoqués quand une intrusion est possible, c'est-à-dire après :

- un clic sur **Se déconnecter partout**, dans la page du compte ;
- le choix d'un nouveau mot de passe avec un lien de réinitialisation ;
- la reprise d'un compte administrateur avec `tidholdctl recover-admin` ;
- la désactivation du compte (le réactiver ne fait pas revenir les jetons) ;
- le verrouillage du serveur, qui touche tous les comptes.
