# Faire tourner Tidhold derrière Nginx Proxy Manager

Nginx Proxy Manager (NPM) reçoit les requêtes HTTPS et les transmet à Tidhold. Ses réglages par défaut conviennent aux pages
web, pas aux transferts de fichiers : il refuse les corps de plus de 1 Mo et recopie chaque envoi sur son propre disque avant de
le transmettre. Ce guide le règle pour Tidhold.

## Déclarer le proxy à Tidhold

Renseigner `Tidhold:ReverseProxy:KnownProxies` avec l'adresse de la machine NPM, telle que Tidhold la voit. Sans ce réglage,
Tidhold ignore l'en-tête `X-Forwarded-For` et toutes les requêtes semblent venir de NPM : la limitation de débit, les
verrouillages et fail2ban viseraient alors le proxy au lieu du client.

## Réglages de l'hôte proxy

1. Dans NPM, ouvrir l'hôte proxy de Tidhold. **Scheme** : `http`, avec l'adresse et le port de Tidhold (`5000` par défaut) :
   NPM termine HTTPS et transmet `X-Forwarded-Proto: https`, que Tidhold lit parce que NPM est dans `KnownProxies`. Le
   tronçon entre NPM et Tidhold est protégé par le pare-feu, qui ne laisse que NPM joindre ce port. Activer aussi **Block Common Exploits** et **Websockets Support**.
2. Dans l'onglet **SSL**, choisir le certificat, puis activer **Force SSL** et **HTTP/2 Support**. Laisser HSTS à Tidhold, qui l'envoie lui-même (`Tidhold:Hsts`).
3. Dans l'onglet **Advanced**, coller :

   ```nginx
   # Envoi le plus gros ; garder la même valeur que Tidhold:Files:MaximumUploadBytes (10 Gio par défaut).
   client_max_body_size 10g;

   # Transmettre envois et téléchargements au fil de l'eau, sans les recopier d'abord sur le disque de NPM.
   proxy_request_buffering off;
   proxy_buffering off;
   proxy_max_temp_file_size 0;

   # Une connexion lente peut mettre longtemps à envoyer un gros fichier.
   proxy_read_timeout 3600s;
   proxy_send_timeout 3600s;
   ```

4. Enregistrer, puis envoyer depuis l'interface de Tidhold un fichier de plus de 1 Mo pour vérifier les réglages.

## En cas de problème

| Symptôme | Cause |
|----------|-------|
| Les envois de plus de 1 Mo échouent avec « 413 Request Entity Too Large » renvoyé par nginx | `client_max_body_size` manque ou est trop petit. |
| Les gros envois s'arrêtent au bout de 60 secondes | `proxy_read_timeout` manque. |
| Le disque de NPM se remplit pendant les gros envois | `proxy_request_buffering off` manque. |
| Les messages de la discussion n'apparaissent qu'après un rechargement, ou en retard | Un intermédiaire retient le flux d'événements entre le navigateur et Tidhold : vérifiez que `proxy_buffering off` est présent, et qu'aucun autre proxy ou CDN placé devant ne met les réponses en mémoire tampon. Tidhold envoie aussi `X-Accel-Buffering: no`. |
| Un client WebDAV ne se connecte pas, ou chaque dossier semble vide | Un intermédiaire placé devant Tidhold refuse les méthodes WebDAV (`PROPFIND`, `MKCOL`, `MOVE`, `COPY`, `LOCK`) ou retire les en-têtes `Authorization`, `Depth`, `Destination` et `Overwrite`. NPM les transmet tels quels ; un CDN ou un pare-feu applicatif placé devant peut ne pas le faire. |
| Tidhold répond 413 avec un problème JSON | Le fichier dépasse `Tidhold:Files:MaximumUploadBytes`. |
| Tidhold répond 507 | Le disque de l'emplacement de stockage aurait moins d'espace libre que `Tidhold:Storage:MinimumFreeSpaceMegabytes`. |
