# Bannir les clients abusifs avec fail2ban

[Documentation](../README.fr.md) · [English version](fail2ban.md)

Tidhold note chaque événement suspect dans un journal de sécurité. fail2ban lit ce journal et bannit les adresses qui y
reviennent trop souvent.

## Le journal de sécurité

- Emplacement : `logs/security.log` dans le dossier de données, ou le fichier que vous indiquez dans
  `Tidhold:Security:LogFile`.
- Format : un événement par ligne, avec l'heure UTC :

  ```
  2026-12-19T08:30:05.123Z event=rate-limit-exceeded client=203.0.113.7 path="/files"
  ```

- Les événements sur lesquels fail2ban peut bannir :

  | Événement | Écrit quand |
  |-----------|-------------|
  | `rate-limit-exceeded` | Une adresse cliente envoie plus de `Tidhold:RateLimiting:PermitLimit` requêtes par période `Tidhold:RateLimiting:Window` (300 par minute par défaut). |
  | `sign-in-failed` | Le nom d'utilisateur ou le mot de passe est incorrect, ou le compte est verrouillé. Aussi quand quelqu'un se trompe de mot de passe actuel, pour le changer ou pour confirmer un réglage sensible. |
  | `sign-in-blocked` | Une tentative de connexion vient d'une adresse verrouillée après `Tidhold:SignInProtection:AddressMaxFailures` échecs. |
  | `setup-code-rejected` | Le code saisi pour créer le premier administrateur est incorrect. |
  | `second-factor-failed` | Le mot de passe était bon, mais pas le code d'authentification ou le code de secours, à la connexion ou pour confirmer un réglage sensible. |
  | `passkey-failed` | Quelqu'un essaie de se connecter avec une clé d'accès inconnue, supprimée ou invalide. |
  | `link-token-rejected` | Quelqu'un ouvre un lien d'invitation ou de réinitialisation du mot de passe inconnu, déjà utilisé ou expiré. |
  | `public-link-password-failed` | Le mot de passe d'un lien public est incorrect. |
  | `app-password-failed` | Le nom d'utilisateur ou le mot de passe d'application est incorrect sur WebDAV (`/dav/`). |
  | `api-token-rejected` | Un jeton d'API est inconnu, expiré ou révoqué, ou il vient d'un réseau qu'il n'autorise pas (`/api/v1/`). |
  | `address-blocked` | Une requête vient d'un réseau de la liste de blocage, inscrit par un administrateur ou par un bannissement automatique. |

  Le journal contient aussi des événements que le filtre fourni ignore volontairement :

  - `public-link-not-found` : quelqu'un a demandé un lien public inconnu, expiré ou révoqué. Un jeton ne se devine pas :
    ce n'est donc pas une attaque. De plus, il suffit d'une page web ou d'un e-mail pour que le navigateur d'un visiteur
    demande un lien mort. En bannissant sur cet événement, vous laisseriez n'importe qui faire bannir un visiteur ou le
    propriétaire du lien.
  - `setting-changed` : un administrateur a modifié un réglage depuis l'écran. La ligne donne son nom, le réglage,
    l'ancienne et la nouvelle valeur, pour informer les autres administrateurs.
  - `allowed-networks-changed` : un administrateur, ou la commande `tidholdctl allowed-networks clear`, a modifié une
    liste de réseaux autorisés.
  - `address-banned` : Tidhold a banni lui-même une adresse (voir plus bas). Les échecs qui ont mené à ce bannissement
    figurent déjà dans le journal sous la forme `sign-in-failed`, et il ne faut pas les compter deux fois.
  - `automatic-ban-limit-reached` : le nombre de bannissements automatiques a atteint `Tidhold:AutoBan:MaximumEntries`.
    Cette ligne n'est écrite qu'une fois.
  - `lockdown-started`, `lockdown-lifted`, `admin-recovery-requested` et `admin-recovery-used` : quelqu'un a utilisé
    `tidholdctl lockdown` ou `tidholdctl recover-admin` sur le serveur (voir
    [Si le serveur a été compromis](emergency.fr.md)).

  Les événements d'accès refusé viendront avec les fonctionnalités qui les produisent.
- Un client ne peut pas falsifier le journal. Le chemin est encodé en pourcentage : une URL ne peut donc ajouter ni une
  ligne, ni un faux champ `client=`.
- Un afflux de requêtes ne remplit pas le disque. `rate-limit-exceeded`, `sign-in-blocked` et `address-blocked` ne sont
  écrits qu'une fois par client et par minute (`Tidhold:Security:EventInterval`). Avec la jail par défaut, il faut donc
  5 minutes d'abus sur 10 minutes pour bannir un tel client. Les autres événements sont écrits à chaque fois : 5 mots de
  passe incorrects suffisent.
- Confiez la rotation du fichier à logrotate. Vous n'avez rien à prévoir du côté de Tidhold, qui rouvre le fichier pour
  chaque ligne, avec ou sans `copytruncate` :

  ```
  /var/lib/tidhold/logs/security.log {
      weekly
      rotate 8
      compress
      missingok
      notifempty
  }
  ```

- En IPv6, un client peut changer d'adresse à l'intérieur de son /64. Tidhold continue de le limiter, car il compte tout
  le /64 comme un seul client. fail2ban, lui, ne bannit que l'adresse inscrite dans la ligne, et le client lui échappe.

## L'adresse du client doit être la vraie

Derrière Nginx Proxy Manager, toutes les requêtes arrivent du proxy. Déclarez-le pour que Tidhold lise la véritable
adresse du client dans `X-Forwarded-For` :

```json
"Tidhold": {
  "ReverseProxy": {
    "KnownProxies": [ "192.168.1.10" ],
    "KnownNetworks": [ ]
  }
}
```

Pour déclarer tout un réseau, par exemple le réseau Docker du proxy (`172.18.0.0/16`), indiquez sa plage CIDR dans
`KnownNetworks`. Tidhold ignore ces en-têtes quand ils viennent d'une autre adresse. Si une valeur n'est ni une adresse
ni une plage CIDR, il refuse de démarrer.

Dans Nginx Proxy Manager, activez « Websockets Support » sur l'hôte. Vous n'avez rien d'autre à faire : NPM envoie déjà
`X-Forwarded-For` et `X-Forwarded-Proto`.

## Où installer fail2ban

Installez fail2ban sur la machine qui héberge Nginx Proxy Manager, pas dans le conteneur de Tidhold. Un bannissement ne
sert que là où les paquets arrivent d'Internet. Dans le conteneur de Tidhold, ils viennent tous de l'adresse du proxy,
et fail2ban n'y bloquerait rien.

Il faut aussi que fail2ban puisse lire le journal de sécurité de Tidhold :

- si les deux sont dans des conteneurs du même hôte Proxmox, montez le dossier de données de Tidhold dans le conteneur
  ou sur l'hôte du proxy, en lecture seule ;
- s'ils sont sur des machines différentes, partagez le dossier `logs` en lecture seule sur le réseau, ou transférez le
  fichier avec rsyslog.

Même sans fail2ban, Tidhold bannit les adresses les plus insistantes. Une adresse que la protection de la connexion a
verrouillée 3 fois en 24 heures entre dans la liste de blocage pour 30 jours, et toutes ses requêtes reçoivent une
réponse 403. Vous la voyez dans **Administration > Réseaux bloqués**, marquée comme automatique. L'adresse de bouclage,
les proxys déclarés et les réseaux autorisés ne sont jamais bannis. Les réglages se trouvent sous `Tidhold:AutoBan` dans
la [référence de la configuration](../configuration.fr.md#bannissements-automatiques).

fail2ban reste le meilleur moyen d'arrêter un attaquant, car il rejette ses paquets avant qu'ils n'atteignent Tidhold.

## Installation

1. Copiez `deploy/fail2ban/filter.d/tidhold.conf` dans `/etc/fail2ban/filter.d/`.
2. Copiez `deploy/fail2ban/jail.d/tidhold.local` dans `/etc/fail2ban/jail.d/`, puis indiquez le chemin du journal dans
   `logpath`.
3. Dans la jail, ajoutez à `ignoreip` l'adresse de Nginx Proxy Manager et votre réseau local. Une erreur de
   configuration ne pourra ainsi jamais les bannir.
4. Si Nginx Proxy Manager est installé dans Docker, décommentez la ligne `action`. Le trafic vers un conteneur ne passe
   pas par la chaîne INPUT, et seule la chaîne `DOCKER-USER` peut l'arrêter.
5. Testez le filtre sur le vrai journal, puis rechargez fail2ban :

   ```sh
   fail2ban-regex /var/lib/tidhold/logs/security.log /etc/fail2ban/filter.d/tidhold.conf
   fail2ban-client reload
   fail2ban-client status tidhold
   ```

Avec la jail par défaut, une adresse est bannie pendant 1 heure au bout de 5 événements en 10 minutes.

Ne sautez pas l'étape 5. Les tests de Tidhold vérifient que le filtre reconnaît les lignes du journal, mais ils ne
lancent pas fail2ban : c'est chez vous que le filtre rencontre pour la première fois un vrai fail2ban.

## CrowdSec à la place de fail2ban

CrowdSec peut lire le même fichier avec un analyseur que vous écrivez, et son bouncer Nginx bloque les clients au niveau
du proxy. Le format des lignes est stable : les nouveaux champs ne s'ajoutent qu'à la fin.
