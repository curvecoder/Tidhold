# Durcir un serveur Tidhold

Tidhold refuse déjà ce qu'il n'attend pas, et la version livrée limite ce que le service peut faire. Ce guide couvre ce
que seul l'administrateur peut régler autour : le conteneur, le proxy, le réseau et les sauvegardes. Chaque section est
indépendante. Les trois premières prennent quelques minutes et ferment l'essentiel de la surface.

## 1. Garder l'administration sur le réseau local

Indiquez dans `/etc/tidhold/tidhold.json` les réseaux depuis lesquels l'administration répond, par exemple votre réseau
domestique :

```json
"Tidhold": {
  "Administration": { "AllowedNetworks": [ "192.168.68.0/24" ] }
}
```

Depuis tout autre réseau, l'API d'administration refuse chaque requête (403). Cela ne fonctionne qu'une fois le proxy
déclaré dans `Tidhold:ReverseProxy:KnownProxies`. Sinon, toutes les requêtes semblent venir du proxy. L'administration
exige en outre un administrateur connecté avec deux facteurs (application d'authentification ou clé d'accès), quel que
soit ce réglage : un compte administrateur sans second facteur ne peut pas l'ouvrir.

Sans toucher au fichier, un administrateur peut aussi saisir cette liste dans **Administration > Réseaux autorisés**. Si
le fichier indique des réseaux, ce sont eux qui s'appliquent, et l'onglet se contente de les afficher. L'onglet propose
une seconde liste, celle de l'espace connecté. Si elle n'est pas vide, la connexion, l'interface, l'API et WebDAV ne
répondent qu'à ces réseaux. Les liens partagés et les liens de dépôt restent ouverts à tous. Chaque modification demande
de nouveau le mot de passe et le second facteur, et une liste qui ne contient pas votre adresse est refusée. Si vous
perdez l'accès après un changement d'adresse, lancez `sudo /opt/tidhold/bin/tidholdctl allowed-networks clear` sur le
serveur. La commande vide les deux listes et redémarre Tidhold.

Une adresse qui échoue sans cesse à se connecter est bannie par Tidhold lui-même : 3 blocages en 24 heures l'inscrivent
dans la liste de blocage pour 30 jours. Un fail2ban installé sur la machine de Tidhold n'y parviendrait pas, car derrière
le proxy il ne voit que l'adresse du proxy. Pour bloquer au niveau du réseau, fail2ban doit tourner sur la machine du
proxy (voir [fail2ban.fr.md](fail2ban.fr.md)).

## 2. Bloquer les connexions sortantes

Tidhold n'a jamais besoin de joindre Internet. Bloquer le trafic sortant empêche du code lancé par une faille de
télécharger quoi que ce soit ou d'envoyer des données ailleurs.

Le fichier de service refuse déjà toutes les adresses sauf les réseaux locaux (`IPAddressDeny=any`). Dans un conteneur
LXC, cela repose sur une fonction du noyau que Proxmox ne donne pas toujours aux conteneurs : ajoutez donc le pare-feu du
conteneur, qui fonctionne dans tous les cas. Dans l'interface web de Proxmox, sur le conteneur Tidhold :

1. **Firewall > Options** : mettez **Firewall** à **Yes** et **Output policy** à **DROP**. Laissez **Input policy** à
   **ACCEPT**, sauf si vous filtrez déjà le trafic entrant.
2. **Firewall > Add**, direction **out**, action **ACCEPT**, une règle pour chacun :
   - destination votre réseau local (par exemple `192.168.68.0/24`), pour Nginx Proxy Manager et le DNS ;
   - destination les miroirs Debian, protocole `tcp`, ports `80,443`, uniquement pendant la mise à jour du système ou de
     Tidhold. Désactivez ensuite la règle.
3. Dans les réglages **Network** du conteneur, cochez **Firewall** sur son interface réseau, sinon les règles ne
   s'appliquent pas.

Vérifiez depuis le conteneur : `curl -m 5 https://deb.debian.org` doit échouer quand la règle des miroirs est
désactivée, et `curl http://127.0.0.1:5000/health/ready` doit toujours répondre.

`get-tidhold.sh` télécharge les versions depuis GitHub : activez une règle `tcp` port `443` vers toute adresse le temps
de le lancer.

## 3. Réglages du proxy

Dans Nginx Proxy Manager, sur l'hôte proxy de Tidhold (détails dans [nginx-proxy-manager.fr.md](nginx-proxy-manager.fr.md)) :

- **SSL** : Force SSL et HTTP/2 activés. HSTS **désactivé** (Tidhold l'envoie lui-même, deux en-têtes se
  contrediraient).
- **Advanced** : les lignes du guide du proxy, en particulier `proxy_request_buffering off`.
- Transfert en `http` vers l'adresse du conteneur, port `5000`. Le pare-feu du conteneur ne doit laisser que Nginx Proxy
  Manager joindre ce port (une règle **in** avec pour source l'adresse du proxy, puis politique d'entrée **DROP**).
- Un enregistrement DNS `CAA` sur le domaine, comme `0 issue "letsencrypt.org"`, empêche les autres autorités d'émettre
  un certificat pour lui.

## 4. Ce que le fichier de service restreint déjà

`/etc/systemd/system/tidhold.service` est fourni avec chaque version. `get-tidhold.sh` installe le nouveau à chaque mise
à jour. Il lance Tidhold sous le compte `tidhold`, sans privilège ni moyen d'en obtenir, avec un système en lecture seule
sauf le dossier de données, sans accès aux dossiers personnels des autres comptes, avec un jeu réduit d'appels système et
sans réseau sortant. Pour voir la note que systemd lui donne (plus bas vaut mieux, et le fichier de service actuel obtient
environ 2,3) :

```bash
systemd-analyze security tidhold
```

Ne modifiez jamais ce fichier : placez vos propres lignes dans un fichier de `/etc/systemd/system/tidhold.service.d/`,
que les mises à jour conservent.

## 5. Bacs à sable des miniatures et des aperçus Office

Les images et les documents Office sont décodés par du code natif alimenté par des fichiers que toute personne ayant un
compte peut envoyer. Tidhold les décode dans des processus séparés, dans un bac à sable bubblewrap quand le conteneur le
permet : sans réseau et, des données, seulement le fichier lu. Vérifiez qu'il est disponible :

```bash
bwrap --ro-bind / / --unshare-all true && echo "bac à sable disponible"
```

Dans un conteneur Proxmox non privilégié, il faut l'option du conteneur **Options > Features > nesting**. Après l'avoir
activée, redémarrez le conteneur et relancez `get-tidhold.sh` pour qu'il mette le bac à sable en place. Voir
[previews.fr.md](previews.fr.md).

## 6. Des sauvegardes qu'une attaque ne peut pas effacer

Un attaquant ou une mise à jour défaillante qui peut écrire dans les données peut aussi les supprimer, et les sauvegardes
posées sur la même machine avec. Gardez au moins une copie que le conteneur Tidhold ne peut pas atteindre :

- **Proxmox Backup Server** sur une autre machine ou un autre disque, avec une sauvegarde quotidienne du conteneur.
  Donnez à l'hôte Proxmox un utilisateur PBS avec le seul rôle **DatastoreBackup** : il peut ajouter des sauvegardes mais
  ni supprimer ni modifier les anciennes. Réglez l'élagage côté PBS, pas sur l'hôte.
- Activez les **verify jobs** sur le datastore, pour qu'une sauvegarde abîmée soit repérée avant d'en avoir besoin.
- Gardez de temps en temps une copie hors ligne (un disque USB débranché ensuite, ou une synchronisation PBS vers un
  autre site).
- Essayez une restauration une fois, vers un nouveau numéro de conteneur, pour savoir combien de temps elle prend.

Tidhold copie sa base de données au premier démarrage d'une nouvelle version (`backups` dans le dossier de données), mais
ces copies sont sur le même disque : elles protègent d'une mise à jour ratée, pas d'un disque perdu ni d'une attaque.

## 7. Chiffrer le disque

Tidhold ne chiffre pas les fichiers : le serveur doit les lire pour les liens, les partages et les aperçus, donc une clé
qu'il détient serait sur la même machine. Il chiffre les secrets de double facteur dans la base, pour qu'une copie de la
base seule ne les livre pas. Contre le vol d'un disque ou d'une sauvegarde, chiffrez le stockage sous Proxmox :

- **ZFS** : créez un dataset chiffré (`zfs create -o encryption=on -o keyformat=passphrase rpool/tidhold`), ajoutez-le
  comme stockage et placez-y le disque de données du conteneur. Après un redémarrage, déverrouillez-le avec
  `zfs load-key rpool/tidhold`.
- **LVM ou disque simple** : mettez en place LUKS sur le disque (`cryptsetup luksFormat`), ouvrez-le au démarrage et
  construisez le groupe de volumes ou le système de fichiers sur le périphérique ouvert.
- Chiffrez aussi les sauvegardes : Proxmox Backup Server chiffre côté client avec une clé définie dans les réglages du
  stockage sur l'hôte. Gardez une copie de cette clé loin du serveur.

Un disque déverrouillé au démarrage sans phrase secrète protège seulement contre un disque sorti de la machine, pas contre
la machine emportée entière.

## 8. Mises à jour et alertes

- Mettez Tidhold à jour quand une version corrige un problème de sécurité : relancez `get-tidhold.sh`. Une version qui
  échoue à ses contrôles après la bascule est remplacée d'elle-même par la précédente.
- Mettez à jour le système du conteneur : `apt update && apt full-upgrade`, puis redémarrez le conteneur.
- Suivez les versions du dépôt sur GitHub (**Watch > Custom > Releases**) pour en être averti.
- Signalez une faille comme indiqué dans la [politique de sécurité](../../SECURITY.fr.md).

## 9. Mots de passe

Tidhold ne garde aucun mot de passe, seulement son empreinte Argon2id. Quelqu'un qui copie la base doit deviner chaque
mot de passe en recalculant cette empreinte, et chaque essai occupe 19 Mo de mémoire pendant quelques dizaines de
millisecondes. Une carte graphique qui teste des milliards d'empreintes simples par seconde n'en teste plus que
quelques milliers. Un mot de passe enregistré par une version précédente est converti à la prochaine connexion de son
titulaire. Augmenter `Tidhold:Passwords:HashMemoryMegabytes` ou `HashIterations` renchérit chaque essai, et ralentit
chaque connexion.

Par défaut, deux calculs d'empreinte tournent en même temps : une rafale de connexions prend environ 40 Mo. Une
connexion qui attend son tour plus de cinq secondes reçoit « Le serveur est occupé ». Cela ne compte ni contre le
compte, ni pour fail2ban. Sur un serveur mieux doté en mémoire, augmentez `MaximumConcurrentHashes`.

Une empreinte lente ne sauve pas un mot de passe que les attaquants essaient en premier. Tidhold refuse donc comme
nouveau mot de passe le nom d'utilisateur ou le nom affiché du compte, ainsi que les 100 000 mots de passe les plus
fréquents dans les fuites, majuscules ou non. La liste est livrée avec Tidhold : aucun mot de passe ne quitte le
serveur pour être vérifié. Il s'agit du fichier `100k-most-used-passwords-NCSC.txt` de SecLists (licence MIT), établi
par le National Cyber Security Centre britannique à partir des données de Have I Been Pwned. Un mot de passe choisi
avant ce contrôle reste accepté. Si vous en connaissez un de faible, demandez à son titulaire d'en changer.
