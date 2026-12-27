# Performances et dimensionnement

[Documentation](../README.fr.md) · [English version](capacity.md)

Cette page vous aide à choisir une machine pour Tidhold. Elle dit combien de personnes un serveur peut servir, et ce qui
le ralentira en premier. Ce sont des mesures, pas des estimations. Elles viennent de tests de charge faits le
22 décembre 2026 sur Tidhold 0.7.1-alpha.0.13 (commit c104263, avec les corrections décrites en fin de page).

La méthode et ses limites sont décrites plus bas. Vous pourrez ainsi juger si ces chiffres valent pour votre machine.

## L'essentiel

- **Un conteneur avec 1 processeur et 512 Mo de mémoire suffit pour une famille.** Avec ce profil de référence
  (1 processeur, 512 Mo, disque limité à 30 Mo/s) :
  - 25 personnes parcourent leurs photos en même temps, et leurs pages arrivent en moins d'une demi-seconde ;
  - 40 personnes par seconde se connectent sans attendre ;
  - 400 onglets de discussion ouverts reçoivent chaque message en moins de 10 ms ;
  - 200 clients WebDAV demandent toutes les 5 secondes si des fichiers ont changé, et ont leur réponse en moins de
    300 ms.
- **Le disque s'épuise en premier, bien avant le processeur.** Le processeur reste sous 20 % pendant que l'on parcourt
  les photos. Mais quand elles ne tiennent plus toutes en mémoire, il faut les lire sur le disque. À 30 Mo/s, il n'en
  fournit qu'une dizaine par seconde en pleine taille.
- **La mémoire dont Tidhold n'a pas besoin sert de cache disque.** Tidhold occupe environ 240 Mo. Sous la plus forte
  charge, il monte à 450 Mo avec un processeur, et à 520 Mo avec quatre, qui traitent plus de requêtes à la fois. Le
  système garde dans le reste les fichiers lus récemment : une photo revue peu après n'est pas relue sur le disque. Avec
  1 Go au lieu de 512 Mo, 100 personnes ont leurs pages en moins de 300 ms, au lieu de 8 secondes.
- **Le processeur fixe la limite des connexions et des fichiers envoyés depuis la mémoire.** Un processeur accepte
  environ 45 connexions par seconde (Argon2id). Il envoie environ 780 Mo/s d'un fichier déjà en mémoire.
- **La machine de test a bien plus de mémoire, mais chaque serveur était bridé.** Il s'exécutait dans un conteneur avec
  sa propre limite de mémoire, vérifiée avant chaque série. La mémoire de la machine de test ne fausse donc pas ces
  chiffres.

## Méthode

### La machine de test

Les tests ont eu lieu sur un AMD Ryzen 7 5700X (8 cœurs, 16 threads) avec 32 Go de mémoire et un disque NVMe, sous
Docker Desktop et Windows 11 (WSL 2, Linux 6.18, cgroup v2). Le serveur s'exécutait dans un conteneur Debian 12,
installé à partir de l'archive Linux, comme le fait `get-tidhold.sh`.

[k6](https://k6.io) 2.4.0 simulait les utilisateurs depuis un autre conteneur. Il utilisait d'autres processeurs que
ceux du serveur, pour ne jamais lui prendre de temps de calcul. k6 ne sait pas lire sans extension les événements
envoyés par le serveur (server-sent events) : un petit programme Node.js l'a donc remplacé pour la discussion.

### Les données

Le serveur contenait 100 comptes, créés par l'API. Chacun avait 30 petites notes et 6 photos de 4000 × 3000 pixels
(environ 3 Mo chacune), dont les miniatures étaient déjà prêtes. Dix comptes avaient en plus un fichier de 100 Mo.

Chaque série repart de la même copie de ces données, avec le cache de fichiers du système vidé. Aucune ne profite ainsi
du travail de la précédente.

### Les scénarios

Dans chaque scénario, la charge monte par paliers de 30 à 45 secondes. Un palier est réussi si 95 % des réponses
arrivent à temps (500 ms pour une page, 1 seconde pour un message) et si moins de 1 % des requêtes échouent.

| Scénario | Ce que fait chaque personne simulée |
|----------|-------------------------------------|
| Navigation | Ouvre toutes les 5 secondes une page parmi quatre : le dossier personnel, le dossier de photos et ses 6 miniatures, une photo en pleine taille, ou le dossier de notes avec une note. |
| Connexions | Se connecte, chaque fois depuis une nouvelle adresse. Le nombre de connexions par seconde est fixe. |
| Envois | Envoie en boucle un fichier de 64 Mo, comme le fait l'interface web (une requête par fichier). |
| Téléchargements | Télécharge en boucle l'un des fichiers de 100 Mo. |
| Partage | Télécharge le dossier de photos en archive ZIP, ou l'ouvre par un lien public, comme un visiteur : la page, les miniatures, une photo et l'archive. |
| WebDAV | Demande le contenu de deux dossiers toutes les 5 secondes, comme un client de synchronisation qui surveille les modifications. |
| Discussion | Garde un onglet de discussion ouvert et écrit un message toutes les 20 secondes dans un groupe de 5 personnes. On mesure le temps entre l'envoi du message et son arrivée dans l'onglet de chaque membre. |
| Mixte | Fait un peu de tout, comme dans la réalité. Tout le monde navigue et garde la discussion ouverte. La moitié des personnes synchronisent par WebDAV, une sur dix envoie une photo toutes les 20 secondes, et une sur vingt télécharge un gros fichier toutes les 30 secondes. |
| Endurance | Le scénario mixte avec 20 personnes pendant une heure, pour voir si la mémoire continue d'augmenter. |

### Les limites et leur vérification

| Limite | Comment elle a été appliquée | Comment elle a été vérifiée avant de retenir les chiffres |
|--------|------------------------------|-----------------------------------------------------------|
| Processeurs | `docker run --cpus` et `--cpuset-cpus`, sur des cœurs physiques distincts | `cpu.max` du conteneur, puis `openssl speed` avec 1 puis 4 processus : 4 processus ne vont pas plus vite qu'un seul |
| Mémoire | `docker run --memory`, sans swap | `memory.max` et `memory.swap.max` du conteneur |
| Disque | `docker run --device-read-bps` et `--device-write-bps` sur le disque des données | `io.max` du conteneur, puis `dd` en E/S directes dans le dossier de données : 31 Mo/s en écriture et 32 Mo/s en lecture pour une limite de 30 Mo/s |
| Réseau | Seau à jetons `tc` sur l'interface réseau du serveur et sur celle du générateur de charge | Téléchargement d'un fichier de 100 Mo par un lien public, chronométré avec `curl` |

Ces quatre limites se sont bien appliquées. Si l'une d'elles n'avait pas pu être vérifiée, elle ne figurerait pas sur
cette page.

### Ce qui diffère d'un vrai serveur

- **Pas de TLS.** k6 s'adressait à Tidhold comme le fait Nginx Proxy Manager, en HTTP simple avec l'en-tête
  `X-Forwarded-Proto`. C'est le proxy qui chiffre, et il n'a pas été mesuré. S'il partage le processeur de Tidhold,
  prévoyez un peu de puissance pour lui pendant les gros transferts.
- **Un processeur plus rapide.** Un conteneur limité à un processeur reçoit un cœur de la machine de test, donc un cœur
  récent de PC de bureau. Votre processeur est peut-être plus lent. Comparez les deux avec la commande donnée plus bas
  avant de reprendre les chiffres qui dépendent du processeur.
- **Une limite de requêtes relevée.** Toutes les personnes simulées utilisaient quelques comptes et quelques adresses.
  Il a donc fallu relever `Tidhold:RateLimiting:PermitLimit`. Dans la réalité, personne n'approche de la limite par
  défaut.
- **Des miniatures sans bac à sable.** bubblewrap n'est pas installé dans le conteneur de test. Produire une miniature y
  demande donc un peu moins de calcul que chez vous.
- **Pas de mesure des aperçus Office.** LibreOffice n'était pas installé, et la conversion des documents
  ([aperçus](previews.fr.md)) n'entre pas dans ces chiffres.

## Profil de référence : 1 processeur, 512 Mo, disque à 30 Mo/s

Ce profil correspond à un conteneur LXC sous Proxmox, le type de machine pour lequel Tidhold a été conçu.

| Scénario | Dans les objectifs | Au-delà | Première limite atteinte |
|----------|--------------------|---------|--------------------------|
| Navigation | 25 personnes (21 requêtes par seconde), 95 % des pages en 78 ms | 50 personnes : de 0,7 à 4,3 s selon la série | La mémoire servant de cache de fichiers, puis les lectures disque |
| Connexions | 40 par seconde, 95 % en 127 ms | 160 demandées par seconde : 47 acceptées, les autres refusées avec une 503 au bout de 5 s | Le processeur (100 %) |
| Envois | De 1 à 8 à la fois, sans erreur | | Les écritures disque : de 33 à 36 Mo/s au total, quel que soit le nombre d'envois |
| Téléchargements | Le même fichier pour 1 ou 2 personnes : 780 Mo/s | De 4 à 16 fichiers différents à la fois : de 30 à 35 Mo/s au total | Le processeur pour un fichier déjà en mémoire, le disque pour les autres |
| Partage | 8 visiteurs à la fois : page du lien en 134 ms, archive ZIP de 19 Mo en 2,5 s | 16 visiteurs : page du lien en 226 ms, archive en 4,9 s | Aucune ressource saturée : les archives s'attendent les unes les autres (processeur à 43 %) |
| WebDAV | 200 clients, 95 % en 286 ms | 400 clients : 546 ms | Non atteinte : le processeur reste à 21 % |
| Discussion | 400 onglets ouverts, 95 % des messages remis en 8 ms, aucun perdu | Non atteint | |
| Mixte | 5 personnes : pages en 298 ms. 10 personnes : 533 ms | 20 personnes : pages en 957 ms | Les lectures disque, monopolisées par les gros téléchargements |

Aucune requête n'a échoué, et le journal ne contenait aucune erreur SQLite `database is locked`. Tidhold occupait entre
260 et 450 Mo de mémoire résidente. Le conteneur utilisait pourtant ses 512 Mo en entier. Le reste était du cache de
fichiers, que le système libère dès que Tidhold en a besoin.

Un chiffre peut surprendre : le premier palier WebDAV, avec 25 clients, a été plus lent que les suivants (840 ms pour
95 % des requêtes). Les réponses WebDAV indiquent en effet la place qu'occupe chaque compte. Après un démarrage, le
serveur doit la calculer une fois par compte, ce qui est long sur un disque à 30 Mo/s. Il garde ensuite le résultat.

### Endurance

La mémoire de Tidhold ne gonfle pas avec le temps. Pour le vérifier, 20 personnes ont suivi le scénario mixte pendant
une heure, avec le profil de référence. Tidhold occupait 240 Mo pendant les six premières minutes et 242 Mo pendant les
six dernières, avec un pic à 254 Mo. La mémoire allouée par le processus lui-même est passée de 128 à 154 Mo pendant la
première demi-heure, puis n'a pris que 3 Mo pendant la seconde. Elle se stabilise : il n'y a pas de fuite.

Aucune des 64 040 requêtes n'a échoué, et le processeur est resté à 6 %. Les photos de 20 personnes tiennent dans le
cache de fichiers, et tout va donc vite : 95 % des pages sont arrivées en 28 ms, les messages de la discussion en 52 ms
et les réponses WebDAV en 23 ms.

## Un paramètre à la fois

Chacun des profils suivants reprend le profil de référence et n'y change qu'une seule limite. Vous voyez ainsi ce que
vous gagnez à ajouter un processeur, de la mémoire ou un disque plus rapide.

### Processeurs : 1, 2 ou 4

| | 1 processeur | 2 processeurs | 4 processeurs |
|---|---|---|---|
| Connexions acceptées par seconde, au maximum | 47 | 106 | 122 |
| 40 connexions par seconde : 95 % acceptées en | 127 ms | 19 ms | 19 ms |
| 80 connexions par seconde : 95 % acceptées en | premiers refus | 27 ms | 23 ms |
| Affichage d'un dossier pendant 320 connexions par seconde : 95 % en | 57 ms | 16 ms | 10 ms |
| Navigation : personnes servies avec 95 % des pages sous 500 ms | 25 | 25 (50 personnes : 586 ms) | 50 |
| WebDAV, 400 clients : 95 % des réponses en | 546 ms | 295 ms | 190 ms |
| Discussion, 400 onglets ouverts : 95 % des messages remis en | 8 ms | 7 ms | 21 ms |
| Archives ZIP pour 16 visiteurs à la fois : 95 % prêtes en | 4,9 s | 5,1 s | 4,6 s |

![Navigation selon le nombre de processeurs](../images/capacity/browse-by-cpu.svg)

![Connexions selon le nombre de processeurs](../images/capacity/signin-rate.svg)

Ajoutez des processeurs si beaucoup de monde se connecte ou synchronise par WebDAV : c'est du calcul. Pour parcourir des
photos, vous y gagnez peu, car elles viennent toujours du même disque à 30 Mo/s.

Avec 4 processeurs, les connexions plafonnent à 122 par seconde, car Tidhold calcule au plus 2 empreintes de mot de
passe à la fois (`Tidhold:Passwords:MaximumConcurrentHashes`). Grâce à cette limite, une rafale de connexions tient dans
512 Mo.

Au-delà de ces rythmes, le processeur n'a plus le temps de vérifier toutes les connexions. Sur le profil de référence,
celles qui attendent trop reçoivent une 503 avec `Retry-After`, au bout du délai `Tidhold:Passwords:MaximumHashWait`
(5 secondes). Les autres personnes continuent de naviguer pendant la rafale. Ce n'était pas le cas lors des premières
séries. Aucune connexion n'était refusée : elles attendaient, jusqu'à 27 secondes pour 320 demandes par seconde, et
toutes les autres requêtes attendaient avec elles. Ce problème a été corrigé (voir la fin de cette page).

Le tableau suivant compare les deux situations. Pendant chaque rafale, une personne affichait un dossier toutes les
demi-secondes :

| Connexions demandées par seconde | 40 | 160 | 320 |
|---|---|---|---|
| Acceptées par seconde, avant la correction | 40 | 63 | 38 |
| Acceptées par seconde, après | 40 | 47 | 43 |
| Acceptées : 95 % en, avant la correction | 67 ms | 11 s | 25 s |
| Acceptées : 95 % en, après | 127 ms | 5,0 s | 5,0 s |
| Refusées avec une 503, après (aucune avant) : 95 % en | aucun refus | 5,0 s | 5,1 s |
| Affichage d'un dossier pendant la rafale : 95 % en, avant la correction | 50 ms | 9,4 s | 6,9 s |
| Affichage d'un dossier pendant la rafale : 95 % en, après | 29 ms | 48 ms | 57 ms |

Pendant une telle rafale, un processeur accepte maintenant environ 45 connexions par seconde au lieu de 63. Il passe le
reste de son temps à refuser les autres et à répondre au reste des requêtes.

Le tableau des processeurs, plus haut, a été mesuré après la correction. Chaque mot de passe est désormais vérifié sur
son propre thread, pour que le reste du serveur continue de répondre. Avec un seul processeur, cela ralentit un peu les
connexions quand le rythme est calme (127 ms à 40 par seconde). À partir de 2 processeurs, la différence ne se voit
plus.

### Mémoire : 256 Mo, 512 Mo, 1 Go, 2 Go

**256 Mo ne suffisent pas.** Donnez au moins 512 Mo au serveur. Avec 256 Mo, un usage léger fonctionne : 25 personnes
qui naviguent (232 ms), 40 connexions par seconde, de 1 à 4 envois, 10 personnes sur le scénario mixte. Mais le système
a arrêté Tidhold quatre fois, faute de mémoire : avec 100 personnes qui naviguent, puis avec 8 envois simultanés,
8 téléchargements simultanés, et enfin 40 personnes sur le scénario mixte. Tidhold redémarre ensuite, mais les requêtes
en cours échouent.

| | 512 Mo | 1 Go | 2 Go |
|---|---|---|---|
| Navigation, 100 personnes : 95 % des pages en | 8,6 s | 263 ms | 338 ms |
| Navigation, 200 personnes : 95 % des pages en | 18 s | 583 ms | 706 ms |
| 16 téléchargements simultanés de fichiers différents de 100 Mo, au total | 34 Mo/s | 426 Mo/s | 1 007 Mo/s |
| Mixte : personnes servies avec 95 % des pages sous 500 ms | 5 | 5 | 80 |
| Mémoire résidente maximale de Tidhold | 446 Mo | 400 Mo | 417 Mo |

![Navigation selon la mémoire](../images/capacity/browse-by-memory.svg)

La mémoire ajoutée ne sert pas à Tidhold, qui reste entre 400 et 450 Mo sous la plus forte charge. C'est le système qui
la remplit avec les fichiers lus le plus récemment. Avec 1 Go, la plupart des photos consultées y restent, et le disque
à 30 Mo/s n'a presque plus rien à faire. Avec 2 Go, les dix fichiers de 100 Mo y tiennent aussi, et les téléchargements
vont à la vitesse du processeur.

### Disque : 30 Mo/s, 100 Mo/s, sans limite

| | 30 Mo/s | 100 Mo/s | Sans limite (NVMe) |
|---|---|---|---|
| Navigation, 100 personnes : 95 % des pages en | 8,6 s | 342 ms | 294 ms |
| Navigation, 200 personnes : 95 % des pages en | 18 s | 924 ms | 680 ms |
| 8 envois simultanés de 64 Mo, au total | 36 Mo/s | 84 Mo/s | 258 Mo/s |
| 16 téléchargements simultanés de fichiers différents de 100 Mo, au total | 34 Mo/s | 107 Mo/s | 699 Mo/s |
| Mixte, 80 personnes : 95 % des pages en | 25 s | 423 ms | 403 ms |

![Navigation selon la vitesse du disque](../images/capacity/browse-by-disk.svg)

![Gros fichiers selon la vitesse du disque](../images/capacity/transfer-by-disk.svg)

Le disque est ce qui limite en premier le profil de référence. Avec un disque à 100 Mo/s, un seul processeur sert
100 personnes qui naviguent, ou 80 personnes sur le scénario mixte. Si le disque n'est plus un frein, le processeur le
devient pour les envois et les téléchargements : il reçoit environ 250 Mo/s et envoie de 700 à 900 Mo/s.

### Réseau : 10, 100 et 1000 Mbit/s

| | 10 Mbit/s | 100 Mbit/s | 1000 Mbit/s |
|---|---|---|---|
| Téléchargements au total (16 à la fois) | 1,4 Mo/s | 13,6 Mo/s | 34,5 Mo/s (disque) |
| Envois au total | 1,4 Mo/s | 14,7 Mo/s | 35,8 Mo/s (disque) |
| Un seul téléchargement d'un fichier en mémoire | 1,4 Mo/s | 14 Mo/s | 114 Mo/s |
| Navigation, 10 personnes : 95 % des pages en | 20,7 s | 120 ms | Non mesuré |

![Téléchargements selon la vitesse du réseau](../images/capacity/download-by-network.svg)

Le réseau ne ralentit que les transferts, qui plafonnent à la vitesse du lien, comme prévu. À 10 Mbit/s, une photo de
3 Mo en pleine taille met 2,5 secondes à arriver. Parcourir des photos sur un tel lien paraît donc lent, quel que soit
le serveur.

Si votre serveur est chez vous, vos visiteurs extérieurs téléchargent à la vitesse du débit montant de votre connexion.

Les temps de réponse mesurés à 10 et 100 Mbit/s sont pessimistes, mais les débits restent valables. Pour les tests, le
régulateur de trafic rejetait en effet les paquets dès que sa file d'attente de 50 ms était pleine, alors que la plupart
des liens réels sont moins sévères. À 10 Mbit/s, avec 20 personnes ou plus sur le scénario mixte, de 1,5 à 5 % des
requêtes ont échoué parce que leur connexion a expiré.

## Machines types

Ces trois machines ont été testées avec toutes leurs limites à la fois. Pour les deux plus puissantes, le réseau était
limité à 1 Gbit/s.

| | LXC Proxmox (référence) | Petit VPS | NAS ou mini-PC |
|---|---|---|---|
| Processeurs, mémoire, disque | 1, 512 Mo, 30 Mo/s | 1, 1 Go, 150 Mo/s | 4, 4 Go, 150 Mo/s |
| Navigation : personnes servies avec 95 % des pages sous 500 ms | 25 | 100 (339 ms) | 200 (359 ms) |
| Scénario mixte : 95 % des pages pour 80 personnes | 25 s | 480 ms | 464 ms |
| 8 envois simultanés, au total | 36 Mo/s | 125 Mo/s | 118 Mo/s |
| 16 téléchargements simultanés, au total | 34 Mo/s | 146 Mo/s | 146 Mo/s |
| Discussion, 400 onglets ouverts : 95 % des messages remis en | 8 ms | 9 ms | 6 ms |
| Mémoire résidente maximale de Tidhold | 446 Mo | 423 Mo | 450 Mo |
| Première limite | Le disque | Le réseau (1 Gbit/s) pour les transferts | Le réseau (1 Gbit/s) pour les transferts |

Le VPS et le NAS transfèrent les gros fichiers à la même vitesse, environ 120 Mo/s, car c'est ce que permet un lien à
1 Gbit/s. Les quatre processeurs du NAS lui servent pour la navigation, où il accueille deux fois plus de personnes.
Pour ne pas allonger les tests, les scénarios de connexion, de partage et WebDAV n'ont pas été lancés sur ces deux
machines. Reportez-vous pour cela à la section consacrée aux processeurs.

La navigation est rapide jusqu'à 100 personnes sur le VPS et 200 sur le NAS. Au-delà, elle ralentit, alors que le
processeur ne travaille qu'un quart du temps et que le disque ne lit presque rien. Ces tests n'ont pas permis de trouver
ce que les requêtes attendent.

## Ce qui s'épuise en premier

| Machine | Première limite | Que changer |
|---------|-----------------|-------------|
| Disque lent (30 Mo/s) et 512 Mo | Les lectures disque, dès que les photos consultées ne tiennent plus en mémoire | Passer à 1 Go de mémoire, ou à un disque plus rapide |
| Disque rapide, 1 processeur | Le processeur, pour les gros transferts (environ 250 Mo/s reçus, 800 Mo/s envoyés) et pour les connexions (environ 45 par seconde) | Ajouter des processeurs |
| Réseau lent | Le réseau, pour les transferts et les photos en pleine taille | Rien du côté du serveur |
| 256 Mo de mémoire | La mémoire : le système arrête Tidhold sous la charge | Passer à 512 Mo au moins |

Aucune série n'a été freinée par un verrou SQLite : les journaux ne contiennent aucune erreur `database is locked`. Il
en manque deux, celui de l'endurance et celui du profil à 100 Mo/s, perdus à cause d'un défaut du script de test.

## Mesurer votre propre machine

### Processeur

Lancez cette commande, disponible dans toute installation Debian. Elle calcule des empreintes sur un cœur de processeur
pendant 3 secondes :

```sh
openssl speed -seconds 3 -bytes 16384 sha512
```

Relevez le dernier nombre de la dernière ligne, en milliers d'octets par seconde. La machine de test, limitée à un
processeur, obtient environ 815 000 (815 Mo/s). Si vous obtenez la moitié, votre processeur met environ deux fois plus
de temps à calculer les empreintes de mots de passe et les archives. Divisez alors par deux les chiffres de connexions
et de transferts donnés plus haut. Ceux qui dépendent du disque et de la mémoire ne changent pas.

### Disque

Lancez ces commandes dans le dossier de données (`/var/lib/tidhold` par défaut), quand le serveur est peu sollicité.
Elles écrivent 1 Go, le relisent sans passer par le cache de fichiers du système, puis suppriment le fichier :

```sh
cd /var/lib/tidhold
dd if=/dev/zero of=ddtest bs=1M count=1024 oflag=direct status=progress
dd if=ddtest of=/dev/null bs=1M iflag=direct status=progress
rm ddtest
```

Parcourir des photos, c'est lire beaucoup de fichiers de quelques mégaoctets. `fio` s'en approche mieux :

```sh
apt install fio
fio --name=photos --directory=/var/lib/tidhold --rw=randread --bs=1M --size=1G --direct=1 --runtime=30 --time_based
rm /var/lib/tidhold/photos.0.0
```

Comparez vos résultats avec les tableaux ci-dessus. À 30 Mo/s, votre disque correspond au profil de référence. À
100 Mo/s, il correspond au profil à 100 Mo/s.

## Ce qui n'a pas été mesuré

- **Le chiffrement par le proxy**, comme indiqué plus haut.
- **Les aperçus Office**, car ils demandent LibreOffice.
- **Un processeur plus lent.** Les chiffres viennent d'un cœur récent. Comparez le vôtre avec la commande donnée plus
  haut.
- **Le swap.** Les conteneurs n'en avaient pas. Avec du swap, un serveur à court de mémoire ralentit au lieu d'être
  arrêté.
- **Plus de 100 comptes et de 400 onglets de discussion.** La discussion n'a jamais ralenti jusque-là. Sa limite est
  donc plus haut, mais on ne sait pas où.
- **De vrais téléphones et navigateurs.** k6 envoie les mêmes requêtes que l'interface web, mais il n'affiche pas les
  pages et ne décode pas les photos.

## Corrections apportées pendant ces tests

- **Les gros envois pouvaient provoquer l'arrêt du serveur faute de mémoire.** Sur le profil de référence, après des
  navigations et des connexions, il suffisait de deux envois de 64 Mo en même temps. Les données qui attendaient d'être
  écrites sur le disque à 30 Mo/s remplissaient les 512 Mo, et le système arrêtait Tidhold. Maintenant, Tidhold attend
  que le disque ait écrit chaque tranche de 8 Mo avant de continuer (`Tidhold:Files:FlushToDiskBytes`). Un envoi ne
  garde donc jamais plus que cette quantité en mémoire. Les mêmes séries sont ensuite passées sans erreur.
- **Un envoi interrompu était journalisé comme une erreur du serveur.** Quand un téléphone perdait le réseau en plein
  envoi, par exemple, une erreur apparaissait dans le journal et comptait pour l'alerte envoyée à l'administrateur. Le
  client reçoit maintenant une réponse 400, et le journal ne signale plus d'erreur.
- **Une rafale de connexions n'était jamais refusée et bloquait toutes les autres requêtes.** Il y avait deux causes :
  - Chaque compte a un verrou, qui ne laisse passer qu'une connexion à la fois vers les calculs d'empreinte. Le délai
    d'attente ne commençait qu'une fois ce verrou franchi : il n'expirait donc jamais, et les autres connexions
    s'accumulaient devant les verrous, sans limite.
  - Les calculs occupaient les threads que .NET partage entre toutes les requêtes, et il n'en garde que deux ou trois
    sur un processeur. Pendant que deux calculs étaient en cours, tout le reste faisait la queue, jusqu'à 3 500 tâches.

  Maintenant, le délai court dès l'arrivée de la connexion, et chaque calcul a son propre thread (ADR 0043).

## Relancer les tests

Il vous faut Docker. Le script `scripts/Test-Load.ps1` :

1. compile le serveur ;
2. le démarre dans un conteneur avec les limites choisies ;
3. crée les comptes ;
4. vérifie que chaque limite s'applique ;
5. lance les scénarios de `tests/load` ;
6. écrit les résultats dans `<ARTIFACTS_ROOT>/Tidhold/load/<profil>`.

Comptez environ 30 minutes pour un profil entier. Voici le profil de référence, puis une vérification rapide :

```powershell
./scripts/Test-Load.ps1 -ProfileName reference -Cpus 1 -MemoryMegabytes 512 -DiskMegabytesPerSecond 30
./scripts/Test-Load.ps1 -ProfileName smoke -Quick
```

`scripts/Render-CapacityCharts.ps1` dessine ensuite les graphiques de cette page à partir de ces résultats. `verify.ps1`
ne lance aucun de ces deux scripts.
