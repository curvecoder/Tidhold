# Durcir un serveur Tidhold

[Documentation](../README.fr.md) · [English version](hardening.md)

Tidhold se protège déjà lui-même, et le service n'a que les droits dont il a besoin. Reste ce que vous seul pouvez
régler autour de lui : le conteneur, le proxy, le réseau et les sauvegardes.

Commencez par les trois premières sections. Elles prennent quelques minutes et ferment l'essentiel de ce qu'un attaquant
pourrait viser. Les autres se lisent dans l'ordre que vous voulez.

## 1. Garder l'administration sur le réseau local

N'ouvrez l'administration qu'aux réseaux d'où vous l'utilisez. Dans `/etc/tidhold/tidhold.json`, indiquez par exemple
celui de votre domicile :

```json
"Tidhold": {
  "Administration": { "AllowedNetworks": [ "192.168.1.0/24" ] }
}
```

Partout ailleurs, l'API d'administration refuse toutes les requêtes (403). Vérifiez que le proxy est déclaré dans
`Tidhold:ReverseProxy:KnownProxies` : sans cela, toutes les requêtes semblent venir du proxy, et ce réglage ne sert à
rien.

Le réseau ne suffit pas pour entrer. Il faut aussi un compte administrateur connecté avec deux facteurs (une application
d'authentification ou une clé d'accès).

Si vous préférez ne pas toucher au fichier, saisissez la liste dans **Administration > Réseaux autorisés**. Les réseaux
du fichier passent en premier : s'il y en a, l'onglet les affiche sans que vous puissiez les changer.

Dans le même onglet, une seconde liste concerne l'espace connecté. Si vous la remplissez, la connexion, l'interface,
l'API et WebDAV ne répondent plus qu'à ces réseaux. Les liens partagés et les liens de dépôt restent ouverts à tous.

À chaque modification, Tidhold redemande votre mot de passe et votre second facteur. Il refuse une liste qui exclut
votre propre adresse. Si votre adresse change et que vous n'avez plus accès, lancez
`sudo /opt/tidhold/bin/tidholdctl allowed-networks clear` sur le serveur. Cette commande vide les deux listes et
redémarre Tidhold.

Vous n'avez rien à faire contre les échecs de connexion à répétition. Au bout de 3 blocages en 24 heures, Tidhold
inscrit l'adresse sur la liste de blocage pour 30 jours. Un fail2ban installé sur la même machine ne pourrait pas le
faire, car il n'y voit que l'adresse du proxy. Pour bloquer au niveau du réseau, installez-le sur la machine du proxy
(voir [fail2ban.fr.md](fail2ban.fr.md)).

## 2. Bloquer les connexions sortantes

Tidhold fonctionne sans accéder à Internet. Seules exceptions : les alertes et les notifications que vous activez
vous-même, par un ntfy public, par e-mail, par webhook ou vers les téléphones. La page
[Diagnostic et notifications](notifications.fr.md) indique alors ce qu'il faut autoriser. Fermez tout le reste : si
quelqu'un exploite une faille pour lancer du code sur le serveur, ce code ne pourra ni télécharger quoi que ce soit, ni envoyer vos données à l'extérieur.

Le fichier de service bloque déjà toutes les adresses, sauf celles des réseaux locaux (`IPAddressDeny=any`). Mais ce
blocage repose sur une fonction du noyau que Proxmox n'accorde pas toujours aux conteneurs LXC. Ajoutez donc le pare-feu
du conteneur, qui fonctionne dans tous les cas. Dans l'interface web de Proxmox, sur le conteneur de Tidhold :

1. Dans **Firewall > Options**, réglez **Firewall** sur **Yes** et **Output policy** sur **DROP**. Laissez
   **Input policy** sur **ACCEPT**, sauf si vous filtrez déjà le trafic entrant.
2. Dans **Firewall > Add**, créez ces deux règles, avec la direction **out** et l'action **ACCEPT** :
   - vers votre réseau local (par exemple `192.168.1.0/24`), pour Nginx Proxy Manager et le DNS ;
   - vers les miroirs Debian, protocole `tcp`, ports `80,443`. N'activez cette règle que le temps d'une mise à jour du
     système ou de Tidhold.
3. Dans les réglages **Network** du conteneur, cochez **Firewall** sur son interface réseau. Sinon, aucune règle ne
   s'applique.

Désactivez la règle des miroirs et testez depuis le conteneur : `curl -m 5 https://deb.debian.org` doit échouer, et
`curl http://127.0.0.1:5000/health/ready` doit répondre.

Pour lancer `tidholdctl update` ou `get-tidhold.sh`, qui téléchargent les versions depuis GitHub, activez le temps nécessaire une règle `tcp` sur
le port `443` vers n'importe quelle adresse.

## 3. Réglages du proxy

Le [guide de Nginx Proxy Manager](nginx-proxy-manager.fr.md) explique chaque réglage. Voici ceux qui comptent pour la
sécurité, sur l'hôte proxy de Tidhold :

- **SSL** : activez Force SSL et HTTP/2. **Désactivez** HSTS, que Tidhold envoie déjà lui-même : deux en-têtes
  entreraient en conflit.
- **Advanced** : collez les lignes du guide du proxy, en particulier `proxy_request_buffering off`.
- Transmettez les requêtes en `http` à l'adresse du conteneur, sur le port `5000`. Nginx Proxy Manager doit être le seul
  à pouvoir accéder à ce port. Dans le pare-feu du conteneur, ajoutez une règle **in** dont la source est l'adresse du
  proxy, puis passez la politique d'entrée à **DROP**.
- Ajoutez au domaine un enregistrement DNS `CAA`, par exemple `0 issue "letsencrypt.org"`. Aucune autre autorité ne
  pourra alors émettre de certificat pour ce domaine.

## 4. Ce que le fichier de service restreint déjà

Vous n'avez rien à régler ici. Le fichier `/etc/systemd/system/tidhold.service` est fourni avec chaque version, et
`get-tidhold.sh` le remplace à chaque mise à jour. Il lance Tidhold :

- sous le compte `tidhold`, qui n'a aucun privilège ni aucun moyen d'en obtenir ;
- avec un système en lecture seule, sauf le dossier de données ;
- sans accès aux dossiers personnels des autres comptes ;
- avec un nombre réduit d'appels système ;
- sans réseau vers l'extérieur.

systemd peut noter la protection du service. Plus la note est basse, mieux c'est : le fichier actuel obtient environ
2,3.

```bash
systemd-analyze security tidhold
```

Ne modifiez jamais ce fichier. Placez vos propres lignes dans un fichier du dossier
`/etc/systemd/system/tidhold.service.d/`, que les mises à jour conservent.

## 5. Bacs à sable des miniatures et des aperçus Office

Une image ou un document Office peut être piégé, et toute personne qui a un compte peut en envoyer. Tidhold les ouvre
donc dans des processus à part, enfermés dans un bac à sable bubblewrap quand le conteneur s'y prête. Ces processus
n'ont pas de réseau. De vos données, ils ne voient que le fichier en cours de lecture. Vérifiez que le bac à sable est
disponible :

```bash
bwrap --ro-bind / / --unshare-all true && echo "bac à sable disponible"
```

Dans un conteneur Proxmox non privilégié, activez d'abord l'option **Options > Features > nesting**. Redémarrez ensuite
le conteneur et lancez `tidholdctl update`, qui met en place le bac à sable. Voir [previews.fr.md](previews.fr.md).

Un bac à sable peut démarrer dans un shell et échouer dans le service, qui a moins de droits. `get-tidhold.sh` le teste
donc avec les restrictions de `tidhold.service`. Dans certains conteneurs non privilégiés, bubblewrap a besoin qu'on en
lève deux : `PrivateDevices`, pour monter `/proc`, et `RestrictSUIDSGID`, pour ouvrir `/usr`. Le script vous le signale
et n'écrit que le strict nécessaire, dans `/etc/systemd/system/tidhold.service.d/sandbox.conf`. Il refait le test à
chaque passage, et supprime ce fichier dès qu'il ne sert plus. Les documents convertis dans le bac à sable restent sans
périphérique ni réseau (ADR 0051).

Il arrive que le bac à sable ne démarre pas dans le service, même avec ces deux restrictions en moins. Le script vous le
dit. Les miniatures sont alors faites sans bac à sable, et les aperçus Office échouent. Vous trouverez l'erreur de
bubblewrap dans Administration, Diagnostic, avec le dernier aperçu en échec.

## 6. Des sauvegardes qu'une attaque ne peut pas effacer

Un attaquant qui peut écrire dans vos données peut aussi les effacer, avec les sauvegardes rangées sur la même machine.
Une mise à jour qui tourne mal peut en faire autant. Gardez donc au moins une copie hors de portée du conteneur
Tidhold :

- Installez **Proxmox Backup Server** sur une autre machine ou un autre disque, et programmez une sauvegarde du
  conteneur chaque jour. Donnez à l'hôte Proxmox un utilisateur PBS qui n'a que le rôle **DatastoreBackup** : il pourra
  ajouter des sauvegardes, mais ni supprimer ni modifier les anciennes. Réglez leur élagage dans PBS, pas sur l'hôte.
- Activez les **verify jobs** sur le datastore, pour repérer une sauvegarde abîmée avant d'en avoir besoin.
- De temps en temps, faites une copie hors ligne, sur un disque USB que vous débranchez ensuite, ou vers un autre site
  avec une synchronisation PBS.
- Essayez au moins une fois de restaurer une sauvegarde, vers un nouveau numéro de conteneur. Vous saurez combien de
  temps cela prend.

Tidhold fait lui-même deux sortes de copies, qui ne remplacent pas celle-là :

- Au premier démarrage de chaque nouvelle version, il copie sa base dans le dossier `backups` du dossier de données.
  Cette copie vous protège d'une mise à jour ratée. Elle est sur le même disque : elle ne vous protège ni d'une panne de
  ce disque, ni d'une attaque.
- Chaque nuit, `tidholdctl backup` copie le serveur sur un autre disque ([Sauvegardes](backups.fr.md)). Mais le compte
  `tidhold` peut écrire sur ce disque, et donc un attaquant aussi.

## 7. Chiffrer le disque

Tidhold ne chiffre pas vos fichiers. Il doit pouvoir les lire pour les liens, les partages et les aperçus : la clé
serait donc sur la même machine, à côté d'eux. Il chiffre en revanche les secrets des seconds facteurs dans la base,
pour qu'on ne puisse pas les lire avec une simple copie de la base.

Contre le vol d'un disque ou d'une sauvegarde, chiffrez le stockage au niveau de Proxmox :

- **ZFS** : créez un dataset chiffré (`zfs create -o encryption=on -o keyformat=passphrase rpool/tidhold`), ajoutez-le
  comme stockage et placez-y le disque de données du conteneur. Après chaque redémarrage, déverrouillez-le avec
  `zfs load-key rpool/tidhold`.
- **LVM ou disque simple** : chiffrez le disque avec LUKS (`cryptsetup luksFormat`), ouvrez-le au démarrage, puis créez
  le groupe de volumes ou le système de fichiers sur le périphérique ouvert.
- Chiffrez aussi les sauvegardes. Avec Proxmox Backup Server, définissez une clé dans les réglages du stockage sur
  l'hôte : les données sont chiffrées avant d'être envoyées. Gardez une copie de cette clé ailleurs que sur le serveur.

Si le disque se déverrouille au démarrage sans phrase secrète, vous êtes protégé contre le vol du disque seul, pas
contre le vol de la machine entière.

## 8. Mises à jour et alertes

- Mettez Tidhold à jour dès qu'une version corrige un problème de sécurité : lancez `tidholdctl update`. Si la nouvelle
  version échoue à ses contrôles, la précédente est remise en place automatiquement.
- Mettez à jour le système du conteneur avec `apt update && apt full-upgrade`, puis redémarrez le conteneur.
- Pour être averti des nouvelles versions, suivez le dépôt sur GitHub (**Watch > Custom > Releases**).
- Pour signaler une faille, suivez la [politique de sécurité](../../SECURITY.fr.md).

## 9. Mots de passe

Tidhold ne conserve aucun mot de passe, seulement son empreinte Argon2id. Celui qui vole la base doit donc deviner
chaque mot de passe, et chaque essai lui coûte 19 Mo de mémoire et quelques dizaines de millisecondes. Une carte
graphique qui teste des milliards d'empreintes simples par seconde n'en teste plus que quelques milliers. Un mot de
passe enregistré par une ancienne version est converti quand son titulaire se connecte.

Vous pouvez rendre chaque essai plus coûteux en augmentant `Tidhold:Passwords:HashMemoryMegabytes` ou `HashIterations`.
Chaque connexion sera alors plus lente, elle aussi.

Par défaut, Tidhold calcule deux empreintes à la fois : même si beaucoup de monde se connecte en même temps, ces calculs
ne prennent qu'environ 40 Mo. Une connexion qui attend son tour plus de cinq secondes est refusée, avec un message qui
dit que le serveur est occupé. Ce refus ne compte pas comme un échec, ni pour le compte ni pour fail2ban. Si votre
serveur a plus de mémoire, augmentez `MaximumConcurrentHashes`.

Une empreinte lente ne protège pas un mot de passe que les attaquants essaient en premier. Tidhold refuse donc les
100 000 mots de passe les plus fréquents dans les fuites de données, ainsi que le nom d'utilisateur et le nom affiché du
compte, en majuscules comme en minuscules. La liste est livrée avec Tidhold, et aucun mot de passe ne quitte le serveur
pour être vérifié. C'est le fichier `100k-most-used-passwords-NCSC.txt` de SecLists (licence MIT), établi par le
National Cyber Security Centre britannique à partir des données de Have I Been Pwned.

Les mots de passe choisis avant ce contrôle restent acceptés. Si vous savez que l'un d'eux est faible, demandez à son
titulaire de le changer.
