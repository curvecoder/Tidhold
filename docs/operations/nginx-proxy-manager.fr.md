# Placer Tidhold derrière Nginx Proxy Manager

Nginx Proxy Manager (NPM) reçoit les requêtes HTTPS et les transmet à Tidhold. Ses réglages par défaut sont prévus pour
des pages web, pas pour des transferts de fichiers :

- il refuse les requêtes de plus de 1 Mo ;
- il recopie chaque envoi sur son propre disque avant de le transmettre.

Cette page explique comment le régler pour Tidhold.

## Déclarer le proxy à Tidhold

Dans `Tidhold:ReverseProxy:KnownProxies`, indiquez l'adresse de la machine NPM telle que Tidhold la voit. Sans ce
réglage, Tidhold ignore l'en-tête `X-Forwarded-For` et toutes les requêtes semblent venir de NPM. La limitation de
débit, le verrouillage des comptes et fail2ban viseraient alors le proxy au lieu du client.

Tant que le proxy n'est pas déclaré, Tidhold voit aussi chaque requête comme du HTTP simple. Ses cookies de connexion ne
circulent qu'en HTTPS : au lieu de l'interface, le navigateur reçoit une page intitulée « Ouvrez Tidhold par son adresse
HTTPS », avec le code 400. La même page s'affiche quand on ouvre l'adresse de Tidhold lui-même, sans passer par NPM.
`/health/live` et `/health/ready` restent joignables en HTTP simple pour `tidholdctl` et la supervision.

## Réglages de l'hôte proxy

1. Dans NPM, ouvrez l'hôte proxy de Tidhold. Dans **Scheme**, choisissez `http`, avec l'adresse et le port de Tidhold
   (`5000` par défaut). C'est NPM qui gère HTTPS : il transmet `X-Forwarded-Proto: https`, que Tidhold prend en compte
   parce que NPM figure dans `KnownProxies`. Entre NPM et Tidhold, la liaison est protégée par le pare-feu, qui ne
   laisse que NPM accéder à ce port. Activez aussi **Block Common Exploits** et **Websockets Support**.
2. Dans l'onglet **SSL**, choisissez le certificat, puis activez **Force SSL** et **HTTP/2 Support**. N'activez pas
   HSTS dans NPM : Tidhold l'envoie lui-même (`Tidhold:Hsts`).
3. Dans l'onglet **Advanced**, collez :

   ```nginx
   # Taille maximale d'un envoi. Gardez la même valeur que Tidhold:Files:MaximumUploadBytes (10 Gio par défaut).
   client_max_body_size 10g;

   # Transmettre les envois et les téléchargements au fil de l'eau, sans les recopier sur le disque de NPM.
   proxy_request_buffering off;
   proxy_buffering off;
   proxy_max_temp_file_size 0;

   # Une connexion lente peut mettre longtemps à envoyer un gros fichier.
   proxy_read_timeout 3600s;
   proxy_send_timeout 3600s;
   ```

4. Enregistrez. Pour vérifier les réglages, envoyez un fichier de plus de 1 Mo depuis l'interface de Tidhold.

## En cas de problème

| Symptôme | Cause |
|----------|-------|
| Les envois de plus de 1 Mo échouent avec l'erreur nginx « 413 Request Entity Too Large » | `client_max_body_size` est absent ou trop petit. |
| Les gros envois s'interrompent au bout de 60 secondes | `proxy_read_timeout` est absent. |
| Le disque de NPM se remplit pendant les gros envois | `proxy_request_buffering off` est absent. |
| Les messages de la discussion n'apparaissent qu'après un rechargement, ou en retard | Un intermédiaire retient le flux d'événements entre le navigateur et Tidhold. Vérifiez que `proxy_buffering off` est présent, et qu'aucun autre proxy ou CDN placé devant ne met les réponses en mémoire tampon. Tidhold envoie aussi `X-Accel-Buffering: no`. |
| Un client WebDAV ne parvient pas à se connecter, ou tous les dossiers semblent vides | Un intermédiaire placé devant Tidhold refuse les méthodes WebDAV (`PROPFIND`, `MKCOL`, `MOVE`, `COPY`, `LOCK`) ou supprime les en-têtes `Authorization`, `Depth`, `Destination` et `Overwrite`. NPM les transmet tels quels, mais un CDN ou un pare-feu applicatif placé devant peut les bloquer. |
| Tidhold répond 413 avec un problème au format JSON | Le fichier dépasse `Tidhold:Files:MaximumUploadBytes`. |
| Tidhold répond 507 | Une fois le fichier écrit, il resterait sur le disque de l'emplacement de stockage moins d'espace libre que `Tidhold:Storage:MinimumFreeSpaceMegabytes`. |
| Une page « Ouvrez Tidhold par son adresse HTTPS » avec le code 400 | Le serveur a reçu la requête en HTTP simple. Soit le navigateur a ouvert l'adresse propre de Tidhold, comme `http://192.168.1.20:5000`, au lieu de l'adresse HTTPS de NPM. Soit la requête est bien passée par NPM, mais NPM ne figure pas dans `Tidhold:ReverseProxy:KnownProxies` (ni dans `KnownNetworks`) : Tidhold ignore alors son `X-Forwarded-Proto: https`. Déclarez l'adresse de NPM telle que Tidhold la voit, vérifiez que NPM envoie `X-Forwarded-Proto`, puis redémarrez Tidhold. Le journal donne l'adresse d'un proxy non déclaré qui envoie `X-Forwarded-For`. Les appels de l'API reçoivent le même texte sous forme de problème JSON. |
