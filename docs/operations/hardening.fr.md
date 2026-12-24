# Durcir un serveur Tidhold

Tidhold refuse déjà tout ce qu'il n'attend pas, et chaque version limite ce que le service a le droit de faire. Ce
guide décrit ce que seul l'administrateur peut régler en dehors de Tidhold : le conteneur, le proxy, le réseau et les
sauvegardes. Les sections sont indépendantes les unes des autres. Les trois premières prennent quelques minutes et
ferment l'essentiel de la surface d'attaque.

## 1. Garder l'administration sur le réseau local

Dans `/etc/tidhold/tidhold.json`, indiquez les réseaux depuis lesquels l'administration est accessible, par exemple
votre réseau domestique :

```json
"Tidhold": {
  "Administration": { "AllowedNetworks": [ "192.168.68.0/24" ] }
}
```

Depuis n'importe quel autre réseau, l'API d'administration refuse toutes les requêtes (403). Ce réglage ne fonctionne
que si le proxy est déclaré dans `Tidhold:ReverseProxy:KnownProxies` : sans cela, toutes les requêtes semblent venir
du proxy. Quel que soit ce réglage, l'administration exige aussi un administrateur connecté avec deux facteurs (une
application d'authentification ou une clé d'accès). Un compte administrateur sans second facteur ne peut pas y
accéder.

Vous pouvez aussi saisir cette liste dans **Administration > Réseaux autorisés**, sans modifier le fichier. Si le
fichier contient déjà des réseaux, ce sont eux qui s'appliquent, et l'onglet se contente de les afficher.

L'onglet propose une seconde liste, pour l'espace connecté. Si elle n'est pas vide, la connexion, l'interface, l'API et
WebDAV ne répondent qu'à ces réseaux. Les liens partagés et les liens de dépôt restent accessibles à tous.

Chaque modification redemande le mot de passe et le second facteur. Une liste qui exclut votre propre adresse est
refusée. Si vous perdez l'accès après un changement d'adresse, lancez
`sudo /opt/tidhold/bin/tidholdctl allowed-networks clear` sur le serveur. La commande vide les deux listes et redémarre
Tidhold.

Tidhold bannit lui-même une adresse qui multiplie les échecs de connexion : 3 blocages en 24 heures l'inscrivent sur
la liste de blocage pour 30 jours. Un fail2ban installé sur la machine de Tidhold ne pourrait pas le faire, car
derrière le proxy il ne voit que l'adresse du proxy. Pour bloquer au niveau du réseau, installez fail2ban sur la
machine du proxy (voir [fail2ban.fr.md](fail2ban.fr.md)).

## 2. Bloquer les connexions sortantes

Tidhold n'a jamais besoin d'accéder à Internet. Si vous bloquez le trafic sortant, un code lancé grâce à une faille ne
peut ni télécharger quoi que ce soit, ni envoyer des données à l'extérieur.

Le fichier de service refuse déjà toutes les adresses sauf celles des réseaux locaux (`IPAddressDeny=any`). Dans un
conteneur LXC, ce blocage repose sur une fonction du noyau que Proxmox n'accorde pas toujours aux conteneurs. Ajoutez
donc le pare-feu du conteneur, qui fonctionne dans tous les cas. Dans l'interface web de Proxmox, sur le conteneur de
Tidhold :

1. Dans **Firewall > Options**, réglez **Firewall** sur **Yes** et **Output policy** sur **DROP**. Laissez
   **Input policy** sur **ACCEPT**, sauf si vous filtrez déjà le trafic entrant.
2. Dans **Firewall > Add**, créez les règles suivantes, chacune avec la direction **out** et l'action **ACCEPT** :
   - destination : votre réseau local (par exemple `192.168.68.0/24`), pour Nginx Proxy Manager et le DNS ;
   - destination : les miroirs Debian, protocole `tcp`, ports `80,443`. Activez cette règle seulement pendant les
     mises à jour du système ou de Tidhold, puis désactivez-la.
3. Dans les réglages **Network** du conteneur, cochez **Firewall** sur son interface réseau. Sinon, les règles ne
   s'appliquent pas.

Vérifiez depuis le conteneur : quand la règle des miroirs est désactivée, `curl -m 5 https://deb.debian.org` doit
échouer, alors que `curl http://127.0.0.1:5000/health/ready` doit toujours répondre.

`get-tidhold.sh` télécharge les versions depuis GitHub. Pendant que vous le lancez, activez une règle `tcp` sur le port
`443` vers n'importe quelle adresse.

## 3. Réglages du proxy

Dans Nginx Proxy Manager, sur l'hôte proxy de Tidhold (voir le détail dans
[nginx-proxy-manager.fr.md](nginx-proxy-manager.fr.md)) :

- **SSL** : activez Force SSL et HTTP/2. **Désactivez** HSTS : Tidhold l'envoie déjà lui-même, et deux en-têtes
  entreraient en conflit.
- **Advanced** : collez les lignes du guide du proxy, en particulier `proxy_request_buffering off`.
- Transmettez les requêtes en `http` à l'adresse du conteneur, sur le port `5000`. Le pare-feu du conteneur ne doit
  laisser que Nginx Proxy Manager accéder à ce port : ajoutez une règle **in** dont la source est l'adresse du proxy,
  puis passez la politique d'entrée à **DROP**.
- Ajoutez au domaine un enregistrement DNS `CAA`, par exemple `0 issue "letsencrypt.org"`. Les autres autorités ne
  pourront alors pas émettre de certificat pour ce domaine.

## 4. Ce que le fichier de service restreint déjà

`/etc/systemd/system/tidhold.service` est fourni avec chaque version, et `get-tidhold.sh` installe le nouveau à chaque
mise à jour. Ce fichier lance Tidhold :

- sous le compte `tidhold`, sans aucun privilège ni moyen d'en obtenir ;
- avec un système en lecture seule, à l'exception du dossier de données ;
- sans accès aux dossiers personnels des autres comptes ;
- avec un jeu réduit d'appels système ;
- sans réseau sortant.

Pour voir la note que systemd attribue au service, lancez la commande suivante. Plus la note est basse, mieux c'est, et
le fichier actuel obtient environ 2,3 :

```bash
systemd-analyze security tidhold
```

Ne modifiez jamais ce fichier. Placez vos propres lignes dans un fichier du dossier
`/etc/systemd/system/tidhold.service.d/`, que les mises à jour conservent.

## 5. Bacs à sable des miniatures et des aperçus Office

Les images et les documents Office sont décodés par du code natif, à partir de fichiers que n'importe quel titulaire
d'un compte peut envoyer. Tidhold les décode donc dans des processus séparés, à l'intérieur d'un bac à sable
bubblewrap si le conteneur le permet. Ces processus n'ont pas de réseau et, parmi les données, ne voient que le fichier
en cours de lecture. Vérifiez que le bac à sable est disponible :

```bash
bwrap --ro-bind / / --unshare-all true && echo "bac à sable disponible"
```

Dans un conteneur Proxmox non privilégié, il faut activer l'option **Options > Features > nesting** du conteneur.
Redémarrez ensuite le conteneur et relancez `get-tidhold.sh` pour qu'il mette en place le bac à sable. Voir
[previews.fr.md](previews.fr.md).

Un bac à sable qui démarre dans un shell peut quand même échouer dans le service, plus restreint. C'est pourquoi
`get-tidhold.sh` le teste avec les restrictions de `tidhold.service`. Dans certains conteneurs non privilégiés,
bubblewrap a besoin que deux d'entre elles soient levées : `PrivateDevices`, pour monter `/proc`, et `RestrictSUIDSGID`,
pour ouvrir `/usr`. Le script écrit alors le strict nécessaire dans
`/etc/systemd/system/tidhold.service.d/sandbox.conf` et vous le signale. Il refait le test à chaque passage et supprime
le fichier dès qu'il ne sert plus. Les documents convertis dans le bac à sable restent sans périphérique ni réseau
(ADR 0051).

Si le script indique que le bac à sable ne démarre pas dans le service, même avec ces deux restrictions levées, les
miniatures sont faites sans bac à sable et les aperçus Office échouent. Administration, Diagnostic affiche alors le
dernier aperçu en échec, avec l'erreur renvoyée par bubblewrap.

## 6. Des sauvegardes qu'une attaque ne peut pas effacer

Un attaquant, ou une mise à jour défaillante, qui peut écrire dans les données peut aussi les supprimer, et avec elles
les sauvegardes stockées sur la même machine. Gardez au moins une copie hors de portée du conteneur Tidhold :

- Installez **Proxmox Backup Server** sur une autre machine ou un autre disque, et programmez une sauvegarde
  quotidienne du conteneur. Donnez à l'hôte Proxmox un utilisateur PBS qui n'a que le rôle **DatastoreBackup** : il
  peut ajouter des sauvegardes, mais ni supprimer ni modifier les anciennes. Réglez l'élagage du côté de PBS, pas sur
  l'hôte.
- Activez les **verify jobs** sur le datastore, pour repérer une sauvegarde abîmée avant d'en avoir besoin.
- De temps en temps, faites une copie hors ligne (sur un disque USB que vous débranchez ensuite, ou par une
  synchronisation PBS vers un autre site).
- Testez une restauration au moins une fois, vers un nouveau numéro de conteneur, pour savoir combien de temps elle
  prend.

Tidhold copie sa base de données au premier démarrage de chaque nouvelle version (dossier `backups` du dossier de
données). Mais ces copies se trouvent sur le même disque : elles protègent contre une mise à jour ratée, pas contre la
perte du disque ni contre une attaque. `tidholdctl backup` fait chaque nuit des copies sur un autre disque
([Sauvegardes](backups.fr.md)). Le compte `tidhold` peut toutefois y écrire : elles ne remplacent pas une copie hors de
portée du conteneur.

## 7. Chiffrer le disque

Tidhold ne chiffre pas les fichiers. Le serveur doit pouvoir les lire pour les liens, les partages et les aperçus : la
clé se trouverait donc sur la même machine. En revanche, il chiffre dans la base les secrets des seconds facteurs, pour
qu'une simple copie de la base ne suffise pas à les obtenir. Pour vous protéger contre le vol d'un disque ou d'une
sauvegarde, chiffrez le stockage au niveau de Proxmox :

- **ZFS** : créez un dataset chiffré (`zfs create -o encryption=on -o keyformat=passphrase rpool/tidhold`), ajoutez-le
  comme stockage et placez-y le disque de données du conteneur. Après chaque redémarrage, déverrouillez-le avec
  `zfs load-key rpool/tidhold`.
- **LVM ou disque simple** : chiffrez le disque avec LUKS (`cryptsetup luksFormat`), ouvrez-le au démarrage, puis
  créez le groupe de volumes ou le système de fichiers sur le périphérique ouvert.
- Chiffrez aussi les sauvegardes. Proxmox Backup Server chiffre du côté du client, avec une clé que vous définissez
  dans les réglages du stockage sur l'hôte. Conservez une copie de cette clé ailleurs que sur le serveur.

Un disque déverrouillé au démarrage sans phrase secrète ne protège que contre le vol du disque seul, pas contre le vol
de la machine entière.

## 8. Mises à jour et alertes

- Mettez Tidhold à jour dès qu'une version corrige un problème de sécurité : relancez `get-tidhold.sh`. Si une version
  échoue à ses contrôles après la bascule, la version précédente est remise en place automatiquement.
- Mettez à jour le système du conteneur avec `apt update && apt full-upgrade`, puis redémarrez le conteneur.
- Pour être averti des nouvelles versions, suivez le dépôt sur GitHub (**Watch > Custom > Releases**).
- Pour signaler une faille, suivez la [politique de sécurité](../../SECURITY.fr.md).

## 9. Mots de passe

Tidhold ne conserve aucun mot de passe, seulement son empreinte Argon2id. Une personne qui copie la base doit deviner
chaque mot de passe en recalculant cette empreinte. Or chaque essai occupe 19 Mo de mémoire pendant quelques dizaines
de millisecondes. Une carte graphique capable de tester des milliards d'empreintes simples par seconde n'en teste plus
que quelques milliers. Un mot de passe enregistré par une version antérieure est converti à la prochaine connexion de
son titulaire. Augmenter `Tidhold:Passwords:HashMemoryMegabytes` ou `HashIterations` rend chaque essai plus coûteux,
mais ralentit aussi chaque connexion.

Par défaut, deux calculs d'empreinte peuvent avoir lieu en même temps : une rafale de connexions occupe donc environ
40 Mo. Si une connexion attend son tour plus de cinq secondes, la personne reçoit un message indiquant que le serveur
est occupé. Cet échec n'est compté ni contre le compte ni par fail2ban. Sur un serveur qui dispose de plus de mémoire,
augmentez `MaximumConcurrentHashes`.

Une empreinte lente ne protège pas un mot de passe que les attaquants essaient en premier. Tidhold refuse donc comme
nouveau mot de passe le nom d'utilisateur ou le nom affiché du compte, ainsi que les 100 000 mots de passe les plus
fréquents dans les fuites de données, quelle que soit la casse. La liste est livrée avec Tidhold : aucun mot de passe
ne quitte le serveur pour être vérifié. Il s'agit du fichier `100k-most-used-passwords-NCSC.txt` de SecLists (licence
MIT), établi par le National Cyber Security Centre britannique à partir des données de Have I Been Pwned. Les mots de
passe choisis avant ce contrôle restent acceptés. Si vous savez que l'un d'eux est faible, demandez à son titulaire de
le changer.
