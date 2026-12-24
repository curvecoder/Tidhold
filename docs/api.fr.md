# API

[English version](api.md)

Tidhold propose une API pour vos propres scripts et pour des programmes comme Home Assistant. Un script s'identifie
avec un jeton d'API personnel et appelle les routes situées sous `/api/v1/`. Home Assistant peut ainsi lire l'état du
serveur, et écrire dans une conversation grâce à un compte de service. Les choix qui ont guidé cette API sont exposés
dans l'ADR 0041.

## Créer un jeton

1. Ouvrez la page de votre compte en cliquant sur votre nom, en haut à droite, puis allez dans la partie
   **Jetons d'API**.
2. Donnez au jeton un nom qui indique à quoi il sert, par exemple « Script de sauvegarde ».
3. Cochez uniquement les droits dont le script a besoin (voir le tableau plus bas).
4. Choisissez sa durée de vie en jours. Tout jeton a une date de fin : 365 jours au maximum par défaut.
5. Si le script s'exécute toujours depuis le même endroit, indiquez ses réseaux, un par ligne, en notation CIDR (par
   exemple `192.168.1.0/24`). Le jeton sera alors refusé partout ailleurs.
6. Saisissez votre mot de passe, et votre second facteur si le compte en a un, puis cliquez sur
   **Créer un jeton d'API**.

Le jeton ne s'affiche qu'une seule fois. Copiez-le aussitôt dans le script ou dans un gestionnaire de mots de passe :
Tidhold n'en conserve qu'une empreinte et ne peut plus l'afficher. Si vous le perdez, révoquez-le et créez-en un autre.

Un jeton ressemble à `tdh_abcdefghijklmnop_` suivi de 52 autres caractères. Protégez-le comme un mot de passe.

## Droits

| Droit | Ce qu'il permet |
|-------|-----------------|
| `files:read` | Lister, rechercher et télécharger les fichiers, les archives, les miniatures, les aperçus et les versions. |
| `files:write` | Créer des dossiers, envoyer, déplacer et supprimer des fichiers. |
| `shares:read` | Lister les partages que vous avez créés, ceux que vous avez reçus, et vos liens publics. |
| `chat:read` | Lister vos conversations et lire leurs messages. |
| `chat:write` | Envoyer des messages, marquer une conversation comme lue et commencer une conversation. |
| `status:read` | Lire l'état du serveur. Réservé aux administrateurs, et seul droit possible sur son jeton. |

Aucun jeton ne donne accès à l'administration, à la sécurité d'un compte (mot de passe, seconds facteurs, clés
d'accès, mots de passe d'application, jetons), à la corbeille ni à la connexion. Tout cela reste réservé à
l'interface, avec une connexion à deux facteurs.

## Appeler l'API

Envoyez le jeton dans l'en-tête `Authorization`, sur une route située sous `/api/v1/` :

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

Chaque téléchargement porte un en-tête `ETag`, qui change dès que le fichier change. Pour ne remplacer un fichier que si
personne ne l'a modifié depuis votre lecture, renvoyez cette étiquette dans `If-Match`, avec `overwrite=true`. Si le
fichier a changé entre-temps, le serveur répond `412` et garde la version la plus récente. Avec `If-None-Match: *`, il
refuse de remplacer un fichier qui existe déjà.

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" -H 'If-Match: "8de3f2a1b4c5d6e-1a2b"' --data-binary @rapport.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/rapport.pdf&overwrite=true'
```

Ne placez jamais un jeton dans une adresse : les adresses finissent dans les journaux et dans l'historique des
navigateurs.

Réponses possibles du serveur :

| Réponse | Signification |
|---------|---------------|
| `401` | Le jeton est inconnu, expiré ou révoqué, il appartient à un compte désactivé, ou il vient d'un réseau qu'il n'autorise pas. Chacun de ces refus compte comme un échec de connexion pour votre adresse. Au-delà d'un certain nombre, l'adresse est bloquée pendant un moment. |
| `403` | Le jeton n'a pas le droit requis par cette route, ou la route n'accepte pas les jetons. |
| `400` | Le jeton a été envoyé hors de `/api/v1/`, ou en même temps qu'un cookie de session. |
| `412` | Le fichier a changé depuis votre lecture, ou il existe déjà alors que la requête portait `If-None-Match: *`. Rien n'a été écrit. |
| `429` | Ce compte envoie trop de requêtes. Attendez un peu avant de réessayer. |

Les erreurs que le document OpenAPI décrit pour chaque route (`400`, `401`, `403`, `404`, `413` et `429`) ont toutes la
même forme JSON, `ProblemDetails`, envoyée en `application/problem+json` selon la RFC 9457. Ses champs sont `type`,
`title`, `status`, `detail`, `instance` et, pour une saisie invalide, `errors`. Une réponse `429` porte aussi un en-tête
`Retry-After`, en secondes.

Les jetons sont aussi soumis aux réseaux autorisés du serveur. Le verrouillage du serveur révoque tous les jetons.

## La description de l'API

Les routes de `/api/v1/`, leurs paramètres et leurs réponses sont décrits dans un document OpenAPI, consultable sans
connexion à l'adresse `https://<votre domaine>/api/v1/openapi.json`. Une copie se trouve dans
[api/openapi-v1.json](api/openapi-v1.json). Sous `/api/v1/`, les routes et les champs peuvent être ajoutés, mais
jamais supprimés ni modifiés : un script écrit aujourd'hui continuera de fonctionner. Un test compare le document servi à cette copie (ADR 0054).

## L'état du serveur pour Home Assistant

Un administrateur peut créer un jeton de supervision, c'est-à-dire un jeton qui n'a que le droit `status:read`. Ce
jeton ne permet de lire que `GET /api/v1/status`, et seulement depuis les réseaux autorisés pour l'administration.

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

`status` vaut `Healthy`, `Degraded` ou `Unhealthy`. `alerts` liste les alertes émises dont le problème n'est pas encore
résolu. `backup` décrit la dernière exécution de `tidholdctl backup` et reste à `null` tant qu'aucune n'a eu lieu. Son
`result` vaut `succeeded`, `failed` ou `check-failed`, et `lastSuccessAt` donne la fin de la dernière copie dont la
vérification a réussi. Le dossier de destination n'y figure pas : seule l'administration l'affiche. Voir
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

Pour être prévenu immédiatement plutôt que toutes les cinq minutes, envoyez les alertes à Home Assistant par webhook,
comme l'explique [Diagnostic et notifications](operations/notifications.fr.md).

## Envoyer des messages depuis Home Assistant

Un compte de service permet à un programme d'écrire dans la discussion, sans aucun accès aux fichiers.

1. Dans **Administration > Utilisateurs**, créez un compte de service, par exemple nommé « Home Assistant ».
2. Ouvrez ce compte et créez un jeton avec le droit `chat:write`, ainsi que `chat:read` s'il doit retrouver ses
   conversations. Copiez le jeton.
3. Dans Tidhold, la personne à prévenir commence une conversation avec « Home Assistant », ou l'ajoute à une
   conversation de groupe. Un compte de service ne peut ni commencer une conversation, ni inviter qui que ce soit. Il
   n'écrit que là où une personne l'a ajouté, et la personne qui a commencé la conversation peut l'en retirer.
4. Avec le droit `chat:read`, retrouvez l'identifiant de la conversation :

   ```bash
   curl -H "Authorization: Bearer $TOKEN" https://cloud.example.org/api/v1/chat/conversations
   ```

Dans Home Assistant, ajoutez le jeton à `secrets.yaml` (`tidhold_chat_token: "Bearer tdh_..."`), puis une commande
REST dans `configuration.yaml` :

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

Une automatisation peut alors envoyer un message :

```yaml
actions:
  - action: rest_command.tidhold_message
    data:
      conversation: "3f2c9a4e-0b1d-4c7e-9a55-1d2e3f4a5b6c"
      message: "La porte d'entrée est ouverte depuis dix minutes."
```

## Révoquer un jeton

Révoquez un jeton dont vous ne vous servez plus dans la partie **Jetons d'API** de votre compte. Un administrateur voit
dans le panneau de détails de chaque compte combien de jetons il possède. Il peut les révoquer tous d'un coup, par
exemple après la perte d'un ordinateur portable.

Certaines actions révoquent d'un coup tous les jetons d'un compte, car elles font suite à une possible intrusion :

- **Se déconnecter partout**, sur la page du compte ;
- le choix d'un nouveau mot de passe avec un lien de réinitialisation ;
- la reprise d'un compte administrateur avec `tidholdctl recover-admin` ;
- la désactivation du compte (le réactiver ne fait pas revenir les jetons) ;
- le verrouillage du serveur, pour tous les comptes.
