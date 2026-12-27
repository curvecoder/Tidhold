# Placer Tidhold derrière Nginx Proxy Manager

[Documentation](../README.fr.md) · [English version](nginx-proxy-manager.md)

Nginx Proxy Manager (NPM) reçoit les requêtes HTTPS et les transmet à Tidhold. Il est réglé au départ pour des pages
web, pas pour des transferts de fichiers :

- il refuse les requêtes de plus de 1 Mo ;
- il recopie chaque envoi sur son propre disque avant de le transmettre.

Voici comment l'adapter à Tidhold.

## Déclarer le proxy à Tidhold

Inscrivez dans `Tidhold:ReverseProxy:KnownProxies` l'adresse de la machine NPM, telle que Tidhold la voit. Tant que vous
ne l'avez pas fait :

- Tidhold ignore l'en-tête `X-Forwarded-For`, et croit que toutes les requêtes viennent de NPM. La limitation de débit,
  le verrouillage des comptes et fail2ban s'en prendraient alors au proxy, et non au client fautif.
- L'interface ne s'ouvre pas. Tidhold prend chaque requête pour du HTTP simple, alors que ses cookies de connexion ne
  circulent qu'en HTTPS. Le navigateur affiche une page intitulée « Ouvrez Tidhold par son adresse HTTPS », avec le
  code 400.

La même page apparaît si vous ouvrez l'adresse de Tidhold lui-même, sans passer par NPM. Seuls `/health/live` et
`/health/ready` répondent en HTTP simple, pour `tidholdctl` et la supervision.

## Réglages de l'hôte proxy

1. Dans NPM, ouvrez l'hôte proxy de Tidhold. Dans **Scheme**, choisissez `http`, avec l'adresse et le port de Tidhold
   (`5000` par défaut). HTTPS s'arrête à NPM, qui le signale à Tidhold avec `X-Forwarded-Proto: https`. Tidhold en tient
   compte parce que NPM figure dans `KnownProxies`. Entre les deux, c'est le pare-feu qui protège la liaison : il ne
   doit laisser que NPM accéder à ce port. Activez aussi **Block Common Exploits** et **Websockets Support**.
2. Dans l'onglet **SSL**, choisissez le certificat, puis activez **Force SSL** et **HTTP/2 Support**. Laissez HSTS
   désactivé : Tidhold l'envoie lui-même (`Tidhold:Hsts`).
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

4. Enregistrez, puis envoyez un fichier de plus de 1 Mo depuis l'interface de Tidhold pour vérifier que tout passe.

## En cas de problème

| Symptôme | Cause |
|----------|-------|
| Les envois de plus de 1 Mo échouent avec l'erreur nginx « 413 Request Entity Too Large » | `client_max_body_size` est absent ou trop petit. |
| Les gros envois s'interrompent au bout de 60 secondes | `proxy_read_timeout` est absent. |
| Le disque de NPM se remplit pendant les gros envois | `proxy_request_buffering off` est absent. |
| Les messages de la discussion n'apparaissent qu'après un rechargement, ou en retard | Quelque chose retient le flux d'événements entre Tidhold et le navigateur. Vérifiez que `proxy_buffering off` est présent, et qu'aucun autre proxy ou CDN placé devant ne garde les réponses en mémoire tampon. De son côté, Tidhold envoie `X-Accel-Buffering: no`. |
| Un client WebDAV ne parvient pas à se connecter, ou tous les dossiers semblent vides | Un CDN ou un pare-feu applicatif placé devant NPM refuse les méthodes WebDAV (`PROPFIND`, `MKCOL`, `MOVE`, `COPY`, `LOCK`), ou supprime les en-têtes `Authorization`, `Depth`, `Destination` et `Overwrite`. NPM, lui, les transmet tels quels. |
| Tidhold répond 413 avec un problème au format JSON | Le fichier dépasse `Tidhold:Files:MaximumUploadBytes`. |
| Tidhold répond 507 | Le disque est presque plein. Avec ce fichier, il y resterait moins d'espace libre que `Tidhold:Storage:MinimumFreeSpaceMegabytes`. |
| Une page « Ouvrez Tidhold par son adresse HTTPS » avec le code 400 | Vous avez peut-être ouvert l'adresse de Tidhold lui-même, comme `http://192.168.1.20:5000` : prenez l'adresse HTTPS de NPM. Si vous êtes bien passé par NPM, il manque dans `Tidhold:ReverseProxy:KnownProxies` (ou dans `KnownNetworks`), et Tidhold ignore son `X-Forwarded-Proto: https`. Déclarez son adresse telle que Tidhold la voit, vérifiez que NPM envoie `X-Forwarded-Proto`, puis redémarrez Tidhold. Pour trouver cette adresse, lisez le journal : il cite tout proxy non déclaré qui envoie `X-Forwarded-For`. Les appels de l'API reçoivent le même texte, sous forme de problème JSON. |
