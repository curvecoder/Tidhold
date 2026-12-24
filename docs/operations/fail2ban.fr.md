# Bannir les clients abusifs avec fail2ban

Tidhold tient un journal de sécurité, avec une ligne par événement suspect. fail2ban lit ce journal et bannit les
adresses qui reviennent trop souvent.

## Le journal de sécurité

- Emplacement : `logs/security.log` dans le dossier de données, ou le fichier indiqué dans
  `Tidhold:Security:LogFile`.
- Format : un événement par ligne, avec l'heure UTC :

  ```
  2026-12-19T08:30:05.123Z event=rate-limit-exceeded client=203.0.113.7 path="/files"
  ```

- Événements écrits à ce jour :

  | Événement | Écrit quand |
  |-----------|-------------|
  | `rate-limit-exceeded` | Une adresse cliente envoie plus de `Tidhold:RateLimiting:PermitLimit` requêtes par période `Tidhold:RateLimiting:Window` (300 par minute par défaut). |
  | `sign-in-failed` | Nom d'utilisateur ou mot de passe incorrect, compte verrouillé, ou mot de passe actuel incorrect au moment de le changer ou de confirmer un réglage sensible. |
  | `sign-in-blocked` | Une tentative de connexion vient d'une adresse verrouillée après `Tidhold:SignInProtection:AddressMaxFailures` échecs. |
  | `setup-code-rejected` | Code incorrect lors de la création du premier administrateur. |
  | `second-factor-failed` | Code d'authentification ou code de secours incorrect après un mot de passe correct, à la connexion ou lors de la confirmation d'un réglage sensible. |
  | `passkey-failed` | Tentative de connexion avec une clé d'accès inconnue, supprimée ou invalide. |
  | `link-token-rejected` | Lien d'invitation ou de réinitialisation du mot de passe dont le jeton est inconnu, déjà utilisé ou expiré. |
  | `public-link-password-failed` | Mot de passe incorrect sur un lien public. |
  | `app-password-failed` | Nom d'utilisateur ou mot de passe d'application incorrect sur WebDAV (`/dav/`). |
  | `api-token-rejected` | Jeton d'API inconnu, expiré ou révoqué, ou envoyé depuis un réseau qu'il n'autorise pas (`/api/v1/`). |
  | `address-blocked` | Requête venant d'un réseau inscrit sur la liste de blocage, par un administrateur ou par un bannissement automatique. |

  Le journal enregistre aussi `public-link-not-found` (lien public dont le jeton est inconnu, expiré ou révoqué). Le
  filtre fourni l'ignore volontairement. Un jeton ne se devine pas, et n'importe quelle page web ou n'importe quel
  e-mail peut amener le navigateur d'un visiteur à demander un lien mort. Bannir sur cet événement permettrait donc à
  n'importe qui de faire bannir un visiteur, ou le propriétaire du lien.

  Il enregistre aussi `setting-changed` quand un administrateur modifie un réglage depuis l'écran, avec le nom de
  l'administrateur, le réglage, l'ancienne et la nouvelle valeur. Le filtre l'ignore : cet événement informe les autres
  administrateurs de la modification et ne signale pas une attaque. Pour la même raison, il ignore
  `allowed-networks-changed`, écrit quand un administrateur, ou la commande `tidholdctl allowed-networks clear`,
  modifie une liste de réseaux autorisés.

  Il enregistre encore `address-banned` quand Tidhold bannit lui-même une adresse (voir plus bas). Le filtre l'ignore :
  les verrouillages à l'origine du bannissement figurent déjà dans le journal sous la forme `sign-in-failed`, et compter
  aussi le bannissement reviendrait à compter deux fois les mêmes échecs. Il en va de même pour
  `automatic-ban-limit-reached`, écrit une seule fois quand le nombre de bannissements automatiques atteint
  `Tidhold:AutoBan:MaximumEntries`.

  `lockdown-started`, `lockdown-lifted`, `admin-recovery-requested` et `admin-recovery-used` gardent la trace de ce
  qu'un administrateur du serveur a fait avec `tidholdctl lockdown` et `tidholdctl recover-admin` (voir
  [Si le serveur a été compromis](emergency.fr.md)). Le filtre les ignore également.

  Les événements d'accès refusé seront ajoutés avec les fonctionnalités qui les produisent.
- Le chemin est encodé en pourcentage : un client ne peut donc pas ajouter une ligne ni un faux champ `client=` par
  l'URL.
- `rate-limit-exceeded`, `sign-in-blocked` et `address-blocked` ne sont écrits qu'une fois par client et par minute
  (`Tidhold:Security:EventInterval`), pour qu'un afflux de requêtes ne remplisse pas le disque. La jail par défaut
  bannit un tel client après 5 minutes d'abus sur 10 minutes. Les autres événements sont écrits à chaque fois : 5 mots
  de passe incorrects suffisent donc à bannir l'adresse.
- Confiez la rotation du fichier à logrotate, avec ou sans `copytruncate` : Tidhold rouvre le fichier pour chaque ligne.

  ```
  /var/lib/tidhold/logs/security.log {
      weekly
      rotate 8
      compress
      missingok
      notifempty
  }
  ```

- IPv6 : la limitation de débit compte un /64 entier comme un seul client, alors que fail2ban bannit l'adresse inscrite
  dans la ligne. Un client qui change d'adresse à l'intérieur de son /64 reste limité par Tidhold, mais n'est pas banni
  par fail2ban.

## L'adresse du client doit être la vraie

Derrière Nginx Proxy Manager, Tidhold voit toutes les requêtes arriver du proxy. Déclarez le proxy pour que Tidhold
utilise l'adresse indiquée dans `X-Forwarded-For` :

```json
"Tidhold": {
  "ReverseProxy": {
    "KnownProxies": [ "192.168.1.10" ],
    "KnownNetworks": [ ]
  }
}
```

`KnownNetworks` accepte des plages CIDR, par exemple le réseau Docker du proxy (`172.18.0.0/16`). Tidhold ignore ces
en-têtes quand ils viennent de toute autre adresse. Il refuse de démarrer si une valeur n'est ni une adresse ni une
plage CIDR.

Dans Nginx Proxy Manager, activez « Websockets Support » sur l'hôte. NPM envoie déjà `X-Forwarded-For` et
`X-Forwarded-Proto`.

## Où installer fail2ban

Un bannissement doit bloquer le client à l'endroit où ses paquets arrivent d'Internet. Derrière le proxy, tous les
paquets parviennent à Tidhold depuis l'adresse du proxy : un fail2ban installé dans le conteneur de Tidhold ne
bloquerait donc rien.

C'est pourquoi Tidhold bannit aussi lui-même les adresses. Une adresse verrouillée 3 fois en 24 heures par la protection
de la connexion est inscrite sur la liste de blocage pour 30 jours. Toutes ses requêtes reçoivent alors une réponse 403
avant tout autre traitement. Le bannissement apparaît dans **Administration > Réseaux bloqués**, marqué comme
automatique. L'adresse de bouclage, les proxys déclarés et les réseaux autorisés ne sont jamais bannis. Les réglages se
trouvent sous `Tidhold:AutoBan` dans la
[référence de la configuration](../configuration.fr.md#bannissements-automatiques). fail2ban, installé sur la machine du proxy, reste le
meilleur moyen d'arrêter un attaquant, puisqu'il rejette les paquets avant qu'ils n'atteignent Tidhold.

Installez donc fail2ban sur la machine qui héberge Nginx Proxy Manager, et donnez-lui accès en lecture au journal de
sécurité de Tidhold :

- si les deux sont dans des conteneurs du même hôte Proxmox : montez le dossier de données de Tidhold (en lecture
  seule, cela suffit) dans le conteneur ou sur l'hôte du proxy ;
- s'ils sont sur des machines différentes : partagez le dossier `logs` en lecture seule sur le réseau, ou transférez le
  fichier avec rsyslog.

## Installation

1. Copiez `deploy/fail2ban/filter.d/tidhold.conf` dans `/etc/fail2ban/filter.d/`.
2. Copiez `deploy/fail2ban/jail.d/tidhold.local` dans `/etc/fail2ban/jail.d/` et renseignez `logpath`.
3. Dans la jail, ajoutez à `ignoreip` l'adresse de Nginx Proxy Manager et votre réseau local, pour qu'une erreur de
   configuration ne les bannisse jamais.
4. Si Nginx Proxy Manager est installé dans Docker, décommentez la ligne `action`. Docker contourne en effet la chaîne
   INPUT, et seule la chaîne `DOCKER-USER` permet d'arrêter le trafic vers un conteneur.
5. Testez le filtre sur le vrai journal, puis rechargez fail2ban :

   ```sh
   fail2ban-regex /var/lib/tidhold/logs/security.log /etc/fail2ban/filter.d/tidhold.conf
   fail2ban-client reload
   fail2ban-client status tidhold
   ```

Avec la jail par défaut, 5 événements en 10 minutes bannissent l'adresse pendant 1 heure.

La suite de tests de Tidhold vérifie le filtre avec les lignes qu'écrit le serveur. Mais elle n'exécute pas fail2ban
lui-même : l'étape 5 est donc le premier essai avec un vrai fail2ban.

## CrowdSec à la place de fail2ban

CrowdSec peut lire le même fichier avec un analyseur personnalisé, et son bouncer Nginx bloque les clients au niveau du
proxy. Le format de ligne décrit plus haut est stable : les nouveaux champs ne sont ajoutés qu'en fin de ligne.
