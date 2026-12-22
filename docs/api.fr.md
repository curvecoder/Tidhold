# API

[English version](api.md)

Tidhold offre une API pour vos propres scripts et pour des programmes comme Home Assistant. Un script s'identifie avec
un jeton d'API personnel et appelle les routes sous `/api/v1/`. Home Assistant peut ainsi lire l'état du serveur, et
écrire dans une conversation grâce à un compte de service. Les choix qui l'expliquent sont dans l'ADR 0041.

## Créer un jeton

1. Ouvrez la page de votre compte, avec votre nom en haut à droite, section **Jetons d'API**.
2. Donnez au jeton un nom qui dit où il sert, par exemple « Script de sauvegarde ».
3. Cochez seulement les droits dont le script a besoin (voir le tableau plus bas).
4. Choisissez sa durée en jours. Tout jeton a une fin, 365 jours au plus par défaut.
5. Si le script tourne toujours au même endroit, indiquez ses réseaux, un par ligne en notation CIDR, par exemple
   `192.168.1.0/24`. Le jeton sera refusé depuis tout autre endroit.
6. Tapez votre mot de passe, et votre second facteur si le compte en a un, puis créez le jeton.

Le jeton ne s'affiche qu'une fois. Copiez-le tout de suite dans le script ou dans un gestionnaire de mots de passe.
Tidhold n'en garde qu'une empreinte et ne peut plus le montrer. S'il est perdu, révoquez-le et créez-en un autre.

Un jeton ressemble à `tdh_abcdefghijklmnop_` suivi de 52 autres caractères. Protégez-le comme un mot de passe.

## Droits

| Droit | Ce qu'il permet |
|-------|-----------------|
| `files:read` | Lister, chercher et télécharger les fichiers, archives, miniatures, aperçus et versions. |
| `files:write` | Créer des dossiers, envoyer, déplacer et supprimer des fichiers. |
| `shares:read` | Lister les partages que vous avez faits, ceux que vous avez reçus, et vos liens publics. |
| `chat:read` | Lister vos conversations et lire leurs messages. |
| `chat:write` | Envoyer des messages, marquer une conversation comme lue et commencer une conversation. |
| `status:read` | Lire l'état du serveur. Réservé aux administrateurs, et seul sur son jeton. |

Aucun jeton n'ouvre l'administration, la sécurité d'un compte (mot de passe, seconds facteurs, clés d'accès, mots de
passe d'application, jetons), la corbeille ou la connexion. Tout cela reste réservé à l'interface, avec deux facteurs.

## Appeler l'API

Envoyez le jeton dans l'en-tête `Authorization`, sous `/api/v1/` :

```bash
TOKEN='tdh_...'
curl -H "Authorization: Bearer $TOKEN" 'https://cloud.example.org/api/v1/files/list?path=Photos'
```

Créer un dossier :

```bash
curl -X POST -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"path":"Photos/2026"}' https://cloud.example.org/api/v1/files/folders
```

Envoyer un fichier, puis le télécharger :

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" --data-binary @rapport.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/rapport.pdf'
curl -H "Authorization: Bearer $TOKEN" -o rapport.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/rapport.pdf'
```

Ne mettez jamais un jeton dans une adresse : les adresses finissent dans les journaux et dans l'historique des
navigateurs.

Les réponses du serveur :

| Réponse | Sens |
|---------|------|
| `401` | Le jeton est inconnu, expiré ou révoqué, son compte est désactivé, ou il vient d'un réseau qu'il n'autorise pas. Chaque refus compte comme une connexion ratée pour votre adresse. Trop de refus la bloquent un moment. |
| `403` | Le jeton n'a pas le droit de cette route, ou la route n'accepte pas les jetons. |
| `400` | Le jeton a été envoyé hors de `/api/v1/`, ou avec un cookie de session. |
| `429` | Ce compte envoie trop de requêtes. Attendez avant de réessayer. |

Les jetons respectent aussi les réseaux autorisés du serveur. Le verrouillage du serveur révoque tous les jetons.

## La description de l'API

Les routes de `/api/v1/`, leurs paramètres et leurs réponses sont décrits dans un document OpenAPI, à l'adresse
`https://<votre domaine>/api/v1/openapi.json`, lisible sans connexion. Une copie se trouve dans
[api/openapi-v1.json](api/openapi-v1.json). Sous `/api/v1/`, on ajoute des routes et des champs, on n'en retire et on
n'en change jamais. Un script écrit aujourd'hui continuera de fonctionner.

## L'état du serveur pour Home Assistant

Un administrateur peut créer un jeton de supervision, c'est-à-dire un jeton qui n'a que le droit `status:read`. Il lit
`GET /api/v1/status` et rien d'autre, et seulement depuis les réseaux autorisés pour l'administration.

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
  "alerts": [{ "key": "health:free-space", "title": "...", "severity": "warning", "since": "2026-12-22T08:00:00+00:00" }]
}
```

`status` vaut `Healthy`, `Degraded` ou `Unhealthy`. `alerts` liste les alertes dont le problème dure encore.

Dans Home Assistant, placez le jeton dans `secrets.yaml` :

```yaml
tidhold_status_token: "Bearer tdh_..."
```

Puis ajoutez un capteur RESTful dans `configuration.yaml` :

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
```

Pour être prévenu tout de suite plutôt que toutes les cinq minutes, envoyez les alertes à Home Assistant par webhook,
comme l'explique [Diagnostic et notifications](operations/notifications.fr.md).

## Des messages envoyés par Home Assistant

Un compte de service permet à un programme d'écrire dans la messagerie sans aucun accès aux fichiers.

1. Dans **Administration > Utilisateurs**, créez un compte de service, nommé par exemple « Home Assistant ».
2. Ouvrez-le et créez un jeton avec le droit `chat:write`, plus `chat:read` s'il doit retrouver ses conversations.
   Copiez le jeton.
3. Dans Tidhold, la personne à prévenir commence une conversation avec « Home Assistant », ou l'ajoute à une
   conversation de groupe. Un compte de service ne peut ni commencer une conversation ni inviter quelqu'un. Il n'écrit
   que là où une personne l'a amené, et celle qui a commencé la conversation peut le retirer.
4. Retrouvez l'identifiant de la conversation, avec le droit `chat:read` :

   ```bash
   curl -H "Authorization: Bearer $TOKEN" https://cloud.example.org/api/v1/chat/conversations
   ```

Dans Home Assistant, ajoutez le jeton à `secrets.yaml` (`tidhold_chat_token: "Bearer tdh_..."`) et une commande REST
dans `configuration.yaml` :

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

Une automatisation envoie alors un message :

```yaml
actions:
  - action: rest_command.tidhold_message
    data:
      conversation: "3f2c9a4e-0b1d-4c7e-9a55-1d2e3f4a5b6c"
      message: "La porte d'entrée est ouverte depuis dix minutes."
```

## Révoquer un jeton

Révoquez un jeton qui ne sert plus depuis la section **Jetons d'API** de votre compte. Un administrateur voit combien de jetons a chaque
compte dans son panneau de détails, et peut tous les révoquer d'un coup, par exemple quand un ordinateur portable est
perdu.

Certaines actions révoquent d'un coup tous les jetons d'un compte, car elles suivent une intrusion possible :

- **Se déconnecter partout** sur la page du compte.
- Un nouveau mot de passe choisi avec un lien de réinitialisation.
- La reprise d'un compte administrateur avec `tidholdctl recover-admin`.
- La désactivation du compte. Le réactiver ne fait pas revenir les jetons.
- Le verrouillage du serveur, pour tous les comptes.
