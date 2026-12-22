# Capacité et dimensionnement

Cette page indique la charge qu'un serveur Tidhold peut tenir sur une machine donnée, et quelle ressource de la
machine s'épuise en premier. Les chiffres proviennent de tests de charge réalisés le 22 décembre 2026 sur Tidhold
0.7.1-alpha.0.13 (commit c104263, avec les corrections décrites en fin de page). Ce sont des mesures, pas des
estimations. La méthode et ses limites sont décrites plus bas : vous pourrez ainsi juger dans quelle mesure ces
chiffres s'appliquent à votre machine.

## L'essentiel

- **Un conteneur avec 1 processeur et 512 Mo de mémoire suffit pour une famille.** Sur le profil de référence
  (1 processeur, 512 Mo, disque limité à 30 Mo/s) :
  - 25 personnes qui parcourent leurs photos en même temps obtiennent leurs pages en moins d'une demi-seconde ;
  - 40 connexions par seconde passent sans attente ;
  - 400 onglets de discussion ouverts reçoivent chaque message en moins de 10 ms ;
  - 200 clients WebDAV qui recherchent des modifications toutes les 5 secondes obtiennent leur réponse en moins de
    300 ms.
- **Le disque s'épuise en premier, bien avant le processeur.** Sur ce profil, le processeur reste sous 20 % pendant la
  navigation. Dès que les photos consultées ne tiennent plus en mémoire, elles sont lues sur le disque, et un disque à
  30 Mo/s fournit une dizaine de photos en pleine taille par seconde.
- **La mémoire dont Tidhold n'a pas besoin sert de cache disque.** Le processus Tidhold occupe environ 240 Mo, et
  450 Mo au maximum sous la plus forte charge avec un processeur (520 Mo avec quatre, qui traitent davantage de
  requêtes à la fois). Le reste de la mémoire conserve les fichiers lus récemment : une photo consultée une deuxième
  fois n'est pas relue sur le disque. Avec 1 Go au lieu de 512 Mo, 100 personnes naviguent avec des temps de réponse
  inférieurs à 300 ms au lieu de 8 secondes.
- **Le processeur fixe la limite des connexions et des fichiers envoyés depuis la mémoire.** Un processeur vérifie
  environ 70 mots de passe par seconde (Argon2id) et envoie environ 780 Mo/s d'un fichier qu'il a déjà en mémoire.
- **La machine de test dispose de bien plus de mémoire, mais chaque serveur était limité.** Chaque serveur s'exécutait
  dans un conteneur doté de sa propre limite de mémoire, vérifiée avant chaque série. La mémoire de la machine de test
  n'intervient pas dans ces chiffres.

## Méthode

### La machine de test

Un AMD Ryzen 7 5700X (8 cœurs, 16 threads), avec 32 Go de mémoire et un disque NVMe, sous Docker Desktop sur
Windows 11 (WSL 2, Linux 6.18, cgroup v2). Le serveur s'exécutait dans un conteneur Debian 12, installé à partir de
l'archive Linux autonome, comme le fait `get-tidhold.sh`. La charge était produite par [k6](https://k6.io) 2.4.0, dans
un autre conteneur et sur d'autres processeurs que ceux du serveur : le générateur de charge ne prenait ainsi jamais de
temps de calcul au serveur. La discussion a été mesurée par un petit programme Node.js, car k6 ne sait pas lire les
événements envoyés par le serveur (server-sent events) sans extension.

### Les données

Avant chaque série, 100 comptes ont été créés par l'API. Chacun contient 30 petites notes et 6 photos de
4000 × 3000 pixels (environ 3 Mo chacune, miniatures déjà produites). Dix comptes contiennent en plus un fichier de
100 Mo. Chaque série repart de la même copie de ces données, avec le cache de fichiers du système vidé : aucune série
ne profite ainsi de la précédente.

### Les scénarios

Chaque scénario augmente la charge par paliers de 30 à 45 secondes. Un palier est réussi si 95 % des réponses arrivent
dans le délai visé (500 ms pour les pages, 1 seconde pour la remise d'un message) et si moins de 1 % des requêtes
échouent.

| Scénario | Ce que fait chaque personne simulée |
|----------|-------------------------------------|
| Navigation | Toutes les 5 secondes, une page parmi quatre : le dossier personnel, le dossier de photos et ses 6 miniatures, une photo en pleine taille, ou le dossier de notes avec une note. |
| Connexions | Une nouvelle connexion à un rythme fixe par seconde, chaque fois depuis une nouvelle adresse. |
| Envois | Envoie en boucle un fichier de 64 Mo, comme le fait l'interface web (une requête par fichier). |
| Téléchargements | Télécharge en boucle l'un des fichiers de 100 Mo. |
| Partage | Tantôt télécharge le dossier de photos sous forme d'archive ZIP, tantôt l'ouvre comme un visiteur par un lien public : la page, les miniatures, une photo et l'archive. |
| WebDAV | Demande le contenu de deux dossiers toutes les 5 secondes, comme un client de synchronisation qui surveille les modifications. |
| Discussion | Garde un onglet de discussion ouvert et écrit un message toutes les 20 secondes dans un groupe de 5 personnes. Chaque message est chronométré depuis son envoi jusqu'à sa réception dans l'onglet de chaque membre. |
| Mixte | Un mélange réaliste : tout le monde navigue et garde la discussion ouverte, la moitié des personnes synchronisent par WebDAV, une sur dix envoie une photo toutes les 20 secondes et une sur vingt télécharge un gros fichier toutes les 30 secondes. |
| Endurance | Le scénario mixte avec 20 personnes pendant une heure, pour voir si la mémoire continue d'augmenter. |

### Les limites et leur vérification

| Limite | Comment elle a été appliquée | Comment elle a été vérifiée avant de retenir les chiffres |
|--------|------------------------------|-----------------------------------------------------------|
| Processeurs | `docker run --cpus` et `--cpuset-cpus`, sur des cœurs physiques distincts | `cpu.max` du conteneur, puis `openssl speed` avec 1 puis 4 processus : 4 processus ne vont pas plus vite qu'un seul |
| Mémoire | `docker run --memory`, sans swap | `memory.max` et `memory.swap.max` du conteneur |
| Disque | `docker run --device-read-bps` et `--device-write-bps` sur le disque des données | `io.max` du conteneur, puis `dd` en E/S directes dans le dossier de données : 31 Mo/s en écriture et 32 Mo/s en lecture pour une limite de 30 Mo/s |
| Réseau | Seau à jetons `tc` sur l'interface réseau du serveur et sur celle du générateur de charge | Téléchargement d'un fichier de 100 Mo par un lien public, chronométré avec `curl` |

Une limite impossible à vérifier aurait été retirée de cette page. Les quatre limites ont bien été appliquées.

### Les différences avec un vrai serveur

- **Pas de TLS.** Le générateur de charge communique avec Tidhold comme le ferait Nginx Proxy Manager, en HTTP simple
  avec l'en-tête `X-Forwarded-Proto`. Le coût du chiffrement revient au proxy, qui n'a pas été mesuré. Si le proxy
  s'exécute sur le même processeur que Tidhold, prévoyez un peu de temps de calcul pour lui pendant les gros
  transferts.
- **Un processeur plus rapide.** Limiter un conteneur à un processeur lui donne un processeur de la machine de test,
  un modèle de bureau récent. Cela ne reproduit pas un processeur plus lent. Avant d'appliquer à votre machine les
  chiffres qui dépendent du processeur, comparez votre processeur avec la commande donnée plus bas.
- **Une limite de requêtes relevée.** Toutes les personnes simulées viennent d'un petit nombre de comptes et
  d'adresses : `Tidhold:RateLimiting:PermitLimit` a donc été relevé pour les tests. Avec la limite par défaut, une
  personne réelle n'en approche jamais.
- **Des miniatures sans bac à sable.** Comme bubblewrap n'est pas installé dans le conteneur de test, les miniatures ont
  été produites sans bac à sable, ce qui coûte un peu moins cher.
- **Pas de mesure des aperçus Office.** LibreOffice n'était pas installé : les conversions des
  [aperçus](previews.fr.md) ne sont donc pas prises en compte.

## Profil de référence : 1 processeur, 512 Mo, disque à 30 Mo/s

Ce profil correspond à un conteneur LXC Proxmox comme celui pour lequel Tidhold a été conçu.

| Scénario | Dans les objectifs | Au-delà | Première limite atteinte |
|----------|--------------------|---------|--------------------------|
| Navigation | 25 personnes (21 requêtes par seconde), 95 % des pages en 78 ms | 50 personnes : de 0,7 à 4,3 s selon la série | La mémoire servant de cache de fichiers, puis les lectures disque |
| Connexions | 40 par seconde, 95 % en 19 ms | 160 demandées par seconde : 47 acceptées, les autres refusées par une 503 au bout de 5 s | Le processeur (100 %) |
| Envois | De 1 à 8 à la fois, sans erreur | | Les écritures disque : de 33 à 36 Mo/s au total, quel que soit le nombre d'envois |
| Téléchargements | Le même fichier pour 1 ou 2 personnes : 780 Mo/s | De 4 à 16 fichiers différents à la fois : de 30 à 35 Mo/s au total | Le processeur pour un fichier déjà en mémoire, le disque pour les autres |
| Partage | 8 visiteurs à la fois : page du lien en 134 ms, archive ZIP de 19 Mo en 2,5 s | 16 visiteurs : page du lien en 226 ms, archive en 4,9 s | Aucune ressource saturée : les archives s'attendent les unes les autres (processeur à 43 %) |
| WebDAV | 200 clients, 95 % en 286 ms | 400 clients : 546 ms | Non atteinte : le processeur reste à 21 % |
| Discussion | 400 onglets ouverts, 95 % des messages remis en 8 ms, aucun perdu | Non atteint | |
| Mixte | 5 personnes : pages en 298 ms. 10 personnes : 533 ms | 20 personnes : pages en 957 ms | Les lectures disque, accaparées par les gros téléchargements |

Pendant ces séries, le processus Tidhold occupait entre 260 et 450 Mo de mémoire résidente. Le conteneur utilisait la
totalité de ses 512 Mo, le reste étant du cache de fichiers que le système libère dès que le processus en a besoin.
Aucune requête n'a échoué, et le journal ne contenait aucune erreur SQLite `database is locked`.

Le premier palier WebDAV (25 clients) a répondu en 840 ms pour 95 % des requêtes, plus lentement que les paliers
suivants. En effet, les réponses WebDAV indiquent l'espace occupé par chaque compte. Après un démarrage, le serveur
mesure cet espace une fois par compte, ce qui est lent avec un disque à 30 Mo/s, puis garde le résultat pour les
requêtes suivantes.

### Endurance

20 personnes sur le scénario mixte pendant une heure, avec le profil de référence : 64 040 requêtes, aucune en échec.
95 % des pages sont arrivées en 28 ms, les messages de la discussion en 52 ms et les réponses WebDAV en 23 ms, car les
photos de 20 personnes tiennent dans le cache de fichiers. Le processeur est resté à 6 %. La mémoire résidente de
Tidhold était de 240 Mo pendant les six premières minutes et de 242 Mo pendant les six dernières, avec un pic à
254 Mo. La mémoire allouée par le processus lui-même est passée de 128 à 154 Mo pendant la première demi-heure, puis
n'a augmenté que de 3 Mo pendant la seconde : elle se stabilise, il n'y a pas de fuite.

## Un paramètre à la fois

Chacun des profils suivants modifie une seule limite du profil de référence et conserve les autres.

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

Ajouter des processeurs accélère ce qui relève du calcul pur : les connexions et les réponses WebDAV. Cela change peu
de chose à la navigation, car les photos viennent toujours du même disque à 30 Mo/s. Avec 4 processeurs, les
connexions plafonnent à 122 par seconde, car Tidhold calcule au plus 2 empreintes de mot de passe à la fois
(`Tidhold:Passwords:MaximumConcurrentHashes`). C'est ce qui permet à une rafale de connexions de tenir dans 512 Mo.

Au-delà de ces rythmes, les premières séries ne refusaient aucune connexion avec une 503. Les connexions attendaient,
jusqu'à 27 secondes pour 320 demandes par seconde, et les autres requêtes attendaient avec elles. Ce problème a été
corrigé (voir la fin de cette page). Désormais, sur le profil de référence, les connexions que le processeur n'a pas le
temps de vérifier reçoivent une 503 avec `Retry-After` une fois écoulé le délai `Tidhold:Passwords:MaximumHashWait`
(5 secondes), et la navigation continue pendant la rafale. Pour le vérifier, une personne a affiché un dossier toutes
les demi-secondes pendant chaque rafale :

| Connexions demandées par seconde | 40 | 160 | 320 |
|---|---|---|---|
| Acceptées par seconde, avant la correction | 40 | 63 | 38 |
| Acceptées par seconde, après | 40 | 47 | 43 |
| Acceptées : 95 % en, avant la correction | 67 ms | 11 s | 25 s |
| Acceptées : 95 % en, après | 127 ms | 5,0 s | 5,0 s |
| Refusées avec une 503, après (aucune avant) : 95 % en | aucun refus | 5,0 s | 5,1 s |
| Affichage d'un dossier pendant la rafale : 95 % en, avant la correction | 50 ms | 9,4 s | 6,9 s |
| Affichage d'un dossier pendant la rafale : 95 % en, après | 29 ms | 48 ms | 57 ms |

Pendant une telle rafale, un processeur accepte désormais environ 45 connexions par seconde au lieu de 63. Le reste de
son temps est consacré aux connexions refusées et aux autres requêtes. Le tableau des processeurs a été mesuré après la
correction. Avec un seul processeur, une connexion prend un peu plus de temps quand le rythme est calme (127 ms à 40 par
seconde), car chaque vérification de mot de passe tourne désormais sur son propre thread pour que le reste du serveur
continue de répondre. À partir de 2 processeurs, ce coût ne se voit plus.

### Mémoire : 256 Mo, 512 Mo, 1 Go, 2 Go

**256 Mo ne suffisent pas.** Un usage léger fonctionne : 25 personnes qui naviguent (232 ms), 40 connexions par
seconde, de 1 à 4 envois, 10 personnes sur le scénario mixte. Mais sous une charge plus forte, le système a arrêté
Tidhold faute de mémoire à quatre reprises : avec 100 personnes qui naviguent, 8 envois simultanés,
8 téléchargements simultanés et 40 personnes sur le scénario mixte. Le système le redémarre, mais les requêtes en
cours échouent. Donnez au moins 512 Mo au serveur.

| | 512 Mo | 1 Go | 2 Go |
|---|---|---|---|
| Navigation, 100 personnes : 95 % des pages en | 8,6 s | 263 ms | 338 ms |
| Navigation, 200 personnes : 95 % des pages en | 18 s | 583 ms | 706 ms |
| 16 téléchargements simultanés de fichiers différents de 100 Mo, au total | 34 Mo/s | 426 Mo/s | 1 007 Mo/s |
| Mixte : personnes servies avec 95 % des pages sous 500 ms | 5 | 5 | 80 |
| Mémoire résidente maximale de Tidhold | 446 Mo | 400 Mo | 417 Mo |

![Navigation selon la mémoire](../images/capacity/browse-by-memory.svg)

Tidhold lui-même n'utilise pas la mémoire supplémentaire : sa taille résidente reste comprise entre 400 et 450 Mo sous
la plus forte charge. Le système remplit le reste avec les fichiers lus le plus récemment. Avec 1 Go, la plupart des
photos consultées restent en mémoire, et le disque à 30 Mo/s n'est presque plus sollicité. Avec 2 Go, les dix fichiers
de 100 Mo tiennent eux aussi en mémoire, et les téléchargements sont servis depuis la mémoire à la vitesse du
processeur.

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

Le disque est la première limite du profil de référence. À 100 Mo/s, un seul processeur sert 100 personnes qui
naviguent et 80 personnes sur le scénario mixte. Sans limite de disque, ce sont les envois et les téléchargements qui
butent sur le processeur : un processeur reçoit environ 250 Mo/s et envoie de 700 à 900 Mo/s.

### Réseau : 10, 100 et 1000 Mbit/s

| | 10 Mbit/s | 100 Mbit/s | 1000 Mbit/s |
|---|---|---|---|
| Téléchargements au total (16 à la fois) | 1,4 Mo/s | 13,6 Mo/s | 34,5 Mo/s (disque) |
| Envois au total | 1,4 Mo/s | 14,7 Mo/s | 35,8 Mo/s (disque) |
| Un seul téléchargement d'un fichier en mémoire | 1,4 Mo/s | 14 Mo/s | 114 Mo/s |
| Navigation, 10 personnes : 95 % des pages en | 20,7 s | 120 ms | Non mesuré |

![Téléchargements selon la vitesse du réseau](../images/capacity/download-by-network.svg)

Le réseau ne limite que ce qu'il transporte : comme prévu, les transferts plafonnent à la vitesse du lien. Une photo
en pleine taille de 3 Mo met 2,5 secondes à passer sur un lien à 10 Mbit/s. Sur un tel lien, parcourir un dossier de
photos semble donc lent, quel que soit le serveur.

Le limiteur de débit utilisé pour les tests rejette les paquets dès que sa file d'attente de 50 ms est pleine, ce qui
est plus sévère que la plupart des liens réels. À 10 Mbit/s, avec 20 personnes ou plus sur le scénario mixte, de 1,5 à
5 % des requêtes ont échoué parce que leur connexion a expiré. Les temps de réponse mesurés à 10 et 100 Mbit/s sont
donc pessimistes, mais les débits mesurés restent valables.

Avec une connexion domestique, c'est le débit montant de votre box qui détermine la vitesse de téléchargement des
visiteurs extérieurs.

## Machines types

Trois machines issues des mêmes séries, chacune avec toutes ses limites appliquées en même temps. Le réseau était
limité à 1 Gbit/s sur les deux plus puissantes.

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

Le VPS et le NAS transfèrent les gros fichiers à la même vitesse : environ 120 Mo/s, soit ce que permet un lien à
1 Gbit/s. Les quatre processeurs du NAS font la différence sur la navigation, où il sert deux fois plus de personnes.
Pour que la campagne reste courte, les scénarios de connexion, de partage et WebDAV n'ont pas été lancés sur ces deux
profils. Leurs chiffres figurent dans la section consacrée aux processeurs.

Au-delà de 100 personnes sur le VPS et de 200 sur le NAS, la navigation ralentit, alors que le processeur ne travaille
qu'un quart du temps et que le disque ne lit presque rien. Ces tests n'ont pas permis de trouver ce qui attend. En
dessous de ces nombres, les réponses restent rapides.

## Ce qui s'épuise en premier

| Machine | Première limite | Que changer |
|---------|-----------------|-------------|
| Disque lent (30 Mo/s) et 512 Mo | Les lectures disque, dès que les photos consultées ne tiennent plus en mémoire | Passer à 1 Go de mémoire, ou à un disque plus rapide |
| Disque rapide, 1 processeur | Le processeur, pour les gros transferts (environ 250 Mo/s reçus, 800 Mo/s envoyés) et pour les connexions (environ 70 par seconde) | Ajouter des processeurs |
| Réseau lent | Le réseau, pour les transferts et les photos en pleine taille | Rien du côté du serveur |
| 256 Mo de mémoire | La mémoire : le système arrête Tidhold sous la charge | Passer à 512 Mo au moins |

Aucune série n'a buté sur un verrou SQLite : le journal ne contenait aucune erreur `database is locked` dans les
profils dont le journal a été conservé (tous sauf la série d'endurance et le profil à 100 Mo/s, dont les journaux ont
été perdus à cause d'un défaut du script de test).

## Mesurer votre propre machine

### Processeur

Cette commande est disponible dans toute installation Debian. Elle calcule des empreintes sur un cœur de processeur
pendant 3 secondes :

```sh
openssl speed -seconds 3 -bytes 16384 sha512
```

Relevez le dernier nombre de la dernière ligne, exprimé en milliers d'octets par seconde. La machine de test, limitée à
un processeur, donne environ 815 000 (815 Mo/s). Un processeur qui obtient la moitié de cette valeur calcule les
empreintes de mots de passe et les archives environ deux fois moins vite : divisez alors par deux les chiffres de
connexions et de transferts donnés plus haut. Les chiffres liés au disque et à la mémoire ne changent pas.

### Disque

Lancez ces commandes dans le dossier de données (`/var/lib/tidhold` par défaut), à un moment où le serveur est peu
sollicité. Elles écrivent puis relisent 1 Go sans passer par le cache de fichiers du système, puis suppriment le
fichier :

```sh
cd /var/lib/tidhold
dd if=/dev/zero of=ddtest bs=1M count=1024 oflag=direct status=progress
dd if=ddtest of=/dev/null bs=1M iflag=direct status=progress
rm ddtest
```

`fio` donne une image plus fidèle de la navigation dans les photos, qui lit de nombreux fichiers de quelques
mégaoctets :

```sh
apt install fio
fio --name=photos --directory=/var/lib/tidhold --rw=randread --bs=1M --size=1G --direct=1 --runtime=30 --time_based
rm /var/lib/tidhold/photos.0.0
```

Comparez ensuite vos résultats avec les tableaux ci-dessus. Un disque à 30 Mo/s correspond au profil de référence, un
disque à 100 Mo/s au profil à 100 Mo/s.

## Ce qui n'a pas été mesuré

- **Le chiffrement par le proxy**, comme indiqué plus haut.
- **Les aperçus Office**, qui nécessitent LibreOffice.
- **Un processeur plus lent.** Les chiffres proviennent d'un cœur de processeur récent. Utilisez la commande donnée
  plus haut pour comparer le vôtre.
- **Le swap.** Les conteneurs n'en avaient pas. Avec du swap, un serveur à court de mémoire ralentit au lieu d'être
  arrêté.
- **Plus de 100 comptes et de 400 onglets de discussion.** La discussion n'a jamais ralenti dans ces limites : sa
  propre limite se situe donc au-delà.
- **De vrais téléphones et navigateurs.** k6 envoie les mêmes requêtes que l'interface web, mais il n'affiche pas les
  pages et ne décode pas les photos.

## Corrections apportées pendant ces tests

- **Les gros envois pouvaient provoquer l'arrêt du serveur faute de mémoire.** Sur le profil de référence, après des
  navigations et des connexions, deux envois simultanés de 64 Mo remplissaient les 512 Mo de données en attente
  d'écriture sur le disque à 30 Mo/s, et le système arrêtait Tidhold. Désormais, Tidhold attend que le disque ait
  écrit chaque tranche de 8 Mo d'un envoi (`Tidhold:Files:FlushToDiskBytes`). Un envoi ne garde donc jamais plus que
  cette quantité en mémoire en attendant le disque. Les mêmes séries se sont ensuite déroulées sans erreur.
- **Un envoi interrompu était journalisé comme une erreur du serveur.** Quand un client abandonnait un envoi en cours
  de route (par exemple un téléphone qui perd le réseau), une erreur apparaissait dans le journal et comptait pour
  l'alerte d'erreurs de l'administrateur. Ce client reçoit désormais une réponse 400, et aucune erreur n'est
  journalisée.
- **Une rafale de connexions n'était jamais refusée et bloquait toutes les autres requêtes.** Deux causes se
  cumulaient :
  - l'attente d'un calcul d'empreinte ne commençait qu'une fois la connexion entrée dans le verrou de son compte. Ces
    verrous ne laissent passer vers les calculs qu'une connexion par compte à la fois : cette attente n'expirait donc
    jamais, pendant que les autres connexions s'accumulaient sans limite dans les verrous ;
  - les calculs s'exécutaient sur les threads du pool de threads de .NET, qui n'en garde que deux ou trois sur un
    processeur. Pendant que les deux calculs étaient en cours, toutes les autres requêtes attendaient dans sa file, jusqu'à
    3 500 tâches.

  Désormais, l'attente est comptée dès l'arrivée de la connexion, et chaque calcul s'exécute sur un thread qui lui est
  propre (ADR 0043).

## Relancer les tests

Le script `scripts/Test-Load.ps1` :

1. compile le serveur ;
2. le démarre dans un conteneur avec les limites choisies ;
3. crée les comptes ;
4. vérifie que chaque limite s'applique ;
5. lance les scénarios de `tests/load` ;
6. écrit les résultats sous `<ARTIFACTS_ROOT>/Tidhold/load/<profil>`.

Il nécessite Docker. Par exemple, pour le profil de référence, puis pour une vérification rapide :

```powershell
./scripts/Test-Load.ps1 -ProfileName reference -Cpus 1 -MemoryMegabytes 512 -DiskMegabytesPerSecond 30
./scripts/Test-Load.ps1 -ProfileName smoke -Quick
```

`scripts/Render-CapacityCharts.ps1` produit les graphiques de cette page à partir de ces résultats. Aucun de ces deux
scripts ne fait partie de `verify.ps1` : un profil complet prend environ 30 minutes.
