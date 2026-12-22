# Bannir les clients abusifs avec fail2ban

Tidhold écrit un journal de sécurité, à raison d'une ligne par événement suspect. fail2ban le lit et bannit les adresses qui les répètent.

## Le journal de sécurité

- Emplacement : `logs/security.log` sous le dossier de données, ou le fichier indiqué par `Tidhold:Security:LogFile`.
- Format, un événement par ligne, heure UTC :

  ```
  2026-12-19T08:30:05.123Z event=rate-limit-exceeded client=203.0.113.7 path="/files"
  ```

- Événements écrits aujourd'hui :

  | Événement | Écrit quand |
  |-----------|-------------|
  | `rate-limit-exceeded` | Une adresse cliente envoie plus de requêtes que `Tidhold:RateLimiting:PermitLimit` par `Tidhold:RateLimiting:Window` (300 par minute par défaut). |
  | `sign-in-failed` | Nom d'utilisateur ou mot de passe faux, compte verrouillé, ou mot de passe actuel faux lors de son changement ou de la confirmation d'un réglage sensible. |
  | `sign-in-blocked` | Une connexion arrive d'une adresse verrouillée après `Tidhold:SignInProtection:AddressMaxFailures` échecs. |
  | `setup-code-rejected` | Code faux lors de la création du premier administrateur. |
  | `second-factor-failed` | Code d'authentification ou de secours faux après un mot de passe correct, à la connexion ou lors de la confirmation d'un réglage sensible. |
  | `passkey-failed` | Connexion par passkey inconnue, supprimée ou invalide. |
  | `link-token-rejected` | Lien d'invitation ou de réinitialisation avec un jeton inconnu, déjà utilisé ou expiré. |
  | `public-link-password-failed` | Mauvais mot de passe sur un lien public. |
  | `app-password-failed` | Nom d'utilisateur ou mot de passe d'application faux sur WebDAV (`/dav/`). |
  | `api-token-rejected` | Jeton d'API inconnu, expiré ou révoqué, ou envoyé depuis un réseau qu'il n'autorise pas (`/api/v1/`). |
  | `address-blocked` | Requête d'un réseau inscrit sur la liste de blocage, par un administrateur ou par un bannissement automatique. |

  Le journal enregistre aussi `public-link-not-found` (lien public avec un jeton inconnu, expiré ou révoqué). Le filtre
  fourni l'écarte volontairement : un jeton ne se devine pas, et n'importe quelle page web ou courriel peut faire demander un
  lien mort au navigateur d'un visiteur. Bannir sur cet événement permettrait à n'importe qui de faire bannir un visiteur,
  ou le propriétaire.

  Il enregistre aussi `setting-changed` quand un administrateur change un réglage depuis l'écran, avec l'administrateur, le
  réglage, l'ancienne et la nouvelle valeur. Le filtre l'écarte : cet événement informe les autres administrateurs et
  ne signale pas une attaque. Il écarte aussi, pour la même raison, `allowed-networks-changed`, écrit quand un
  administrateur, ou `tidholdctl allowed-networks clear`, modifie une liste de réseaux autorisés.

  Le journal enregistre enfin `address-banned` quand Tidhold bannit lui-même une adresse (voir plus bas). Le filtre
  l'écarte : les blocages à l'origine du bannissement ont déjà été écrits en `sign-in-failed`, et compter le bannissement
  en plus compterait deux fois les mêmes échecs. Il écarte de même `automatic-ban-limit-reached`, écrit une fois quand
  les bannissements automatiques atteignent `Tidhold:AutoBan:MaximumEntries`.

  `lockdown-started`, `lockdown-lifted`, `admin-recovery-requested` et `admin-recovery-used` notent ce qu'un
  administrateur du serveur a fait avec `tidholdctl lockdown` et `tidholdctl recover-admin` (voir
  [Si le serveur a été compromis](emergency.fr.md)). Le filtre les écarte aussi.

  Les événements d'accès refusé arriveront avec les fonctionnalités qui les produisent.
- Le chemin est encodé en pourcentage : un client ne peut ajouter ni une ligne ni un faux champ `client=` par l'URL.
- `rate-limit-exceeded`, `sign-in-blocked` et `address-blocked` sont écrits une fois par client et par minute (`Tidhold:Security:EventInterval`), pour qu'un afflux ne remplisse pas le disque : la jail par défaut bannit un tel client après 5 minutes d'abus sur 10 minutes. Les autres événements sont écrits à chaque fois, donc 5 mots de passe faux bannissent l'adresse aussitôt.
- Faites tourner le fichier avec logrotate, avec ou sans `copytruncate` : Tidhold l'ouvre à chaque ligne.

  ```
  /var/lib/tidhold/logs/security.log {
      weekly
      rotate 8
      compress
      missingok
      notifempty
  }
  ```

- IPv6 : la limitation de débit compte un /64 entier comme un seul client, mais fail2ban bannit l'adresse écrite dans la ligne. Un client qui change d'adresse dans son /64 reste limité par Tidhold, sans être banni par fail2ban.

## L'adresse du client doit être la vraie

Derrière Nginx Proxy Manager, Tidhold voit toutes les requêtes venir du proxy. Déclarez le proxy, pour que Tidhold utilise l'adresse de `X-Forwarded-For` :

```json
"Tidhold": {
  "ReverseProxy": {
    "KnownProxies": [ "192.168.1.10" ],
    "KnownNetworks": [ ]
  }
}
```

`KnownNetworks` accepte des plages CIDR, comme le réseau Docker du proxy (`172.18.0.0/16`). Les en-têtes envoyés depuis toute autre adresse sont ignorés. Tidhold refuse de démarrer si une valeur n'est ni une adresse ni une plage CIDR.

Dans Nginx Proxy Manager, cochez « Websockets Support » sur l'hôte. NPM envoie déjà `X-Forwarded-For` et `X-Forwarded-Proto`.

## Où fail2ban doit tourner

Un bannissement doit bloquer le client là où ses paquets arrivent d'Internet. Derrière le proxy, tous les paquets parviennent à Tidhold depuis l'adresse du proxy : un fail2ban installé dans le conteneur de Tidhold ne bloquerait rien.

C'est pourquoi Tidhold bannit aussi de lui-même. Une adresse bloquée 3 fois en 24 heures par la protection de la
connexion entre dans la liste de blocage pour 30 jours. Ses requêtes reçoivent alors une 403 avant tout autre
traitement. Le bannissement apparaît dans **Administration > Réseaux bloqués**, marqué comme automatique. L'adresse de
bouclage, les proxys déclarés et les réseaux autorisés ne sont jamais bannis. Les réglages se trouvent sous
`Tidhold:AutoBan` dans la [référence de configuration](../configuration.fr.md#bannissements-automatiques). fail2ban sur
la machine du proxy reste le meilleur endroit pour arrêter un attaquant, puisqu'il rejette les paquets avant qu'ils
n'atteignent Tidhold.

Faites tourner fail2ban sur la machine de Nginx Proxy Manager, et rendez-y lisible le journal de sécurité de Tidhold :

- les deux dans des conteneurs du même hôte Proxmox : montez le dossier de données de Tidhold (la lecture seule suffit) dans le conteneur ou l'hôte du proxy ;
- sur des machines différentes : un partage réseau en lecture seule du dossier `logs`, ou un renvoi du fichier par rsyslog.

## Installation

1. Copiez `deploy/fail2ban/filter.d/tidhold.conf` dans `/etc/fail2ban/filter.d/`.
2. Copiez `deploy/fail2ban/jail.d/tidhold.local` dans `/etc/fail2ban/jail.d/` et réglez `logpath`.
3. Ajoutez l'adresse de Nginx Proxy Manager et votre réseau local à `ignoreip` dans la jail, pour qu'une erreur de configuration ne les bannisse jamais.
4. Si Nginx Proxy Manager tourne dans Docker, décommentez la ligne `action` : Docker contourne la chaîne INPUT, et seule `DOCKER-USER` arrête le trafic vers un conteneur.
5. Vérifiez le filtre sur le vrai journal, puis rechargez :

   ```sh
   fail2ban-regex /var/lib/tidhold/logs/security.log /etc/fail2ban/filter.d/tidhold.conf
   fail2ban-client reload
   fail2ban-client status tidhold
   ```

Jail par défaut : 5 événements en 10 minutes bannissent l'adresse pendant 1 heure.

Le filtre est testé par la suite de tests de Tidhold contre les lignes qu'écrit le serveur. fail2ban lui-même ne tourne pas dans cette suite : l'étape 5 est donc le premier passage sur un vrai fail2ban.

## CrowdSec à la place de fail2ban

CrowdSec peut lire le même fichier avec un analyseur personnalisé, et son bouncer Nginx bloque au niveau du proxy. Le format de ligne ci-dessus est stable : les champs ne sont ajoutés qu'en fin de ligne.
