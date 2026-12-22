# Capacité et dimensionnement

Cette page dit ce qu'un serveur Tidhold supporte sur une machine donnée, et quelle partie de la machine cède en premier.
Les chiffres viennent de tests de charge menés le 22 décembre 2026 sur Tidhold 0.7.1-alpha.0.13 (commit c104263, avec
les corrections décrites à la fin). Ils sont mesurés, pas estimés. La méthode et ses limites sont décrites plus bas,
pour que vous puissiez juger ce qui s'applique à votre machine.

## L'essentiel

- **Un conteneur avec 1 processeur et 512 Mo de mémoire suffit pour une famille.** Sur le profil de référence
  (1 processeur, 512 Mo, disque bridé à 30 Mo/s), 25 personnes parcourent leurs photos en même temps et reçoivent leurs
  pages en moins d'une demi-seconde. 40 connexions par seconde passent sans attente. 400 onglets de discussion ouverts
  reçoivent chaque message en moins de 10 ms. 200 clients WebDAV qui vérifient les changements toutes les 5 secondes ont
  leur réponse en moins de 300 ms.
- **Le disque cède en premier, bien avant le processeur.** Sur ce profil, le processeur reste sous 20 % pendant la
  navigation. Dès que les photos consultées ne tiennent plus en mémoire, elles sont lues sur le disque, et un disque à
  30 Mo/s sert une dizaine de photos en pleine taille par seconde.
- **La mémoire en plus sert de cache disque.** Tidhold lui-même occupe environ 240 Mo, et au plus 450 Mo sous la plus
  forte charge sur un processeur (520 Mo sur quatre, qui traitent plus de requêtes à la fois). Le système garde le reste
  pour les fichiers lus récemment. Une photo revue ne touche alors plus le disque. Avec 1 Go au lieu de 512 Mo,
  100 personnes naviguent en moins de 300 ms au lieu de 8 secondes.
- **Le processeur limite les connexions et l'envoi de fichiers déjà en mémoire.** Un processeur vérifie environ
  70 mots de passe par seconde (Argon2id) et envoie environ 780 Mo/s d'un fichier qu'il a déjà en mémoire.
- **La machine de test a bien plus de mémoire, mais chaque serveur était bridé.** Chaque serveur tournait dans un
  conteneur avec sa propre limite de mémoire, vérifiée avant chaque série. La mémoire de la machine de test n'entre pas
  dans ces chiffres.

## Méthode

### La machine de test

Un AMD Ryzen 7 5700X (8 cœurs, 16 threads), 32 Go de mémoire et un disque NVMe, sous Docker Desktop sur Windows 11
(WSL 2, Linux 6.18, cgroup v2). Le serveur tournait dans un conteneur Debian 12, installé depuis l'archive Linux
autonome comme le fait `get-tidhold.sh`. La charge venait de [k6](https://k6.io) 2.4.0, dans un autre conteneur et sur
d'autres processeurs, pour ne jamais prendre de temps de calcul au serveur. La discussion a été mesurée par un petit
programme Node.js, car k6 ne lit pas les événements envoyés par le serveur sans extension.

### Les données

Avant chaque série, 100 comptes ont été créés par l'API. Chacun contient 30 petites notes et 6 photos de 4000 × 3000
pixels (environ 3 Mo chacune, miniatures déjà faites). Dix comptes ont en plus un fichier de 100 Mo. Chaque série part
de la même copie de ces données, cache de fichiers du système vidé, pour qu'aucune ne profite de la précédente.

### Les scénarios

Chaque scénario augmente la charge par paliers de 30 à 45 secondes. Un palier est réussi quand 95 % des réponses
arrivent dans le délai visé (500 ms pour les pages, 1 seconde pour la remise d'un message) et que moins de 1 % des
requêtes échouent.

| Scénario | Ce que fait chaque personne simulée |
|----------|-------------------------------------|
| Navigation | Toutes les 5 secondes, une page parmi quatre : le dossier personnel, le dossier de photos et ses 6 miniatures, une photo en pleine taille, ou le dossier de notes avec une note. |
| Connexions | Une nouvelle connexion à un rythme fixe par seconde, chaque fois depuis une nouvelle adresse. |
| Envois | Envoie un fichier de 64 Mo, encore et encore, comme l'interface web (une requête par fichier). |
| Téléchargements | Télécharge un des fichiers de 100 Mo, encore et encore. |
| Partage | Tantôt télécharge le dossier de photos en archive ZIP, tantôt l'ouvre par un lien public comme un visiteur : la page, les miniatures, une photo et l'archive. |
| WebDAV | Demande le contenu de deux dossiers toutes les 5 secondes, comme un client de synchronisation qui guette les changements. |
| Discussion | Garde un onglet de discussion ouvert et écrit toutes les 20 secondes dans un groupe de 5 personnes. Chaque message est chronométré de l'envoi jusqu'à sa réception dans l'onglet de chaque membre. |
| Mixte | Un mélange réaliste : tout le monde navigue et a la discussion ouverte, la moitié synchronise par WebDAV, un sur dix envoie une photo toutes les 20 secondes et un sur vingt télécharge un gros fichier toutes les 30 secondes. |
| Endurance | Le scénario mixte avec 20 personnes pendant une heure, pour voir si la mémoire continue de grimper. |

### Les limites et leur vérification

| Limite | Comment elle a été posée | Comment elle a été vérifiée avant de garder les chiffres |
|--------|--------------------------|----------------------------------------------------------|
| Processeurs | `docker run --cpus` et `--cpuset-cpus`, sur des cœurs physiques distincts | `cpu.max` du conteneur, puis `openssl speed` avec 1 puis 4 processus : 4 processus ne vont pas plus vite qu'un seul |
| Mémoire | `docker run --memory`, sans swap | `memory.max` et `memory.swap.max` du conteneur |
| Disque | `docker run --device-read-bps` et `--device-write-bps` sur le disque des données | `io.max` du conteneur, puis `dd` en E/S directes dans le dossier des données : 31 Mo/s en écriture et 32 Mo/s en lecture pour une limite à 30 Mo/s |
| Réseau | Seau à jetons `tc` sur l'interface réseau du serveur et du générateur de charge | Téléchargement d'un fichier de 100 Mo par un lien public, chronométré avec `curl` |

Une limite impossible à vérifier aurait été retirée de cette page. Les quatre ont bien joué.

### Ce qui change par rapport à un vrai serveur

- **Pas de TLS.** Le générateur de charge parle à Tidhold comme Nginx Proxy Manager, en HTTP simple avec l'en-tête
  `X-Forwarded-Proto`. Le chiffrement est à la charge du proxy, qui n'a pas été mesuré. Si le proxy tourne sur le même
  processeur que Tidhold, comptez un peu de temps de calcul pour lui pendant les gros transferts.
- **Un processeur plus rapide.** Brider un conteneur à un processeur lui donne un processeur de la machine de test, un
  modèle de bureau récent. Cela ne reproduit pas un processeur plus lent. Comparez le vôtre avec la commande plus bas
  avant de lui appliquer les chiffres liés au processeur.
- **Une limite de requêtes relevée.** Toutes les personnes simulées viennent de peu de comptes et d'adresses, donc
  `Tidhold:RateLimiting:PermitLimit` a été relevé pour les tests. Avec la limite par défaut, une vraie personne n'en
  approche jamais.
- **Des miniatures sans bac à sable.** Le conteneur de test n'a pas bubblewrap, donc les miniatures ont été faites sans,
  ce qui coûte un peu moins qu'avec.
- **Aperçus Office non mesurés.** LibreOffice n'était pas installé, donc les conversions des [aperçus](previews.fr.md) ne
  sont pas comptées.

## Profil de référence : 1 processeur, 512 Mo, disque à 30 Mo/s

C'est un conteneur LXC Proxmox comme celui pour lequel Tidhold a été conçu.

| Scénario | Dans les objectifs | Au-delà | Première limite atteinte |
|----------|--------------------|---------|--------------------------|
| Navigation | 25 personnes (21 requêtes par seconde), 95 % des pages en 78 ms | 50 personnes : 0,7 à 4,3 s selon la série | La mémoire qui sert de cache, puis les lectures disque |
| Connexions | 40 par seconde, 95 % en 19 ms | 160 demandées par seconde : 47 acceptées, les autres refusées par une 503 au bout de 5 s | Le processeur (100 %) |
| Envois | 1 à 8 à la fois, sans erreur | | Les écritures disque : 33 à 36 Mo/s au total, quel que soit le nombre d'envois |
| Téléchargements | Le même fichier pour 1 ou 2 personnes : 780 Mo/s | 4 à 16 fichiers différents à la fois : 30 à 35 Mo/s au total | Le processeur pour un fichier en mémoire, le disque pour les autres |
| Partage | 8 visiteurs à la fois : page du lien en 134 ms, archive ZIP de 19 Mo en 2,5 s | 16 visiteurs : page du lien en 226 ms, archive en 4,9 s | Aucune ressource saturée : les archives s'attendent (processeur à 43 %) |
| WebDAV | 200 clients, 95 % en 286 ms | 400 clients : 546 ms | Non atteinte : le processeur reste à 21 % |
| Discussion | 400 onglets ouverts, 95 % des messages remis en 8 ms, aucun perdu | Non atteint | |
| Mixte | 5 personnes : pages en 298 ms. 10 personnes : 533 ms | 20 personnes : pages en 957 ms | Les lectures disque, prises par les gros téléchargements |

Pendant ces séries, Tidhold occupait entre 260 et 450 Mo de mémoire résidente. Le conteneur remplissait ses 512 Mo, le
reste étant du cache de fichiers que le système rend dès que le processus en a besoin. Aucune requête n'a échoué et le
journal ne montrait aucune erreur SQLite `database is locked`.

Le premier palier WebDAV (25 clients) a répondu en 840 ms pour 95 % des requêtes, plus lentement que les suivants. Les
réponses WebDAV donnent l'espace occupé par chaque compte. Le serveur le mesure une fois par compte après un démarrage,
ce qu'un disque à 30 Mo/s rend lent, puis garde le résultat pour les requêtes suivantes.

### Endurance

20 personnes sur le scénario mixte pendant une heure, sur le profil de référence : 64 040 requêtes, aucune en échec.
95 % des pages sont arrivées en 28 ms, la discussion en 52 ms et les réponses WebDAV en 23 ms, car les photos de
20 personnes tiennent dans le cache de fichiers. Le processeur est resté à 6 %. La mémoire résidente de Tidhold valait
240 Mo pendant les six premières minutes et 242 Mo pendant les six dernières, avec un pic à 254 Mo. La mémoire allouée
par le processus lui-même est passée de 128 à 154 Mo pendant la première demi-heure, puis n'a pris que 3 Mo pendant la
seconde. Elle se stabilise, il n'y a pas de fuite.

## Un paramètre à la fois

Chaque profil ci-dessous change une seule limite du profil de référence et garde les autres.

### Processeurs : 1, 2 ou 4

| | 1 processeur | 2 processeurs | 4 processeurs |
|---|---|---|---|
| Connexions acceptées par seconde, au plus | 69 | 116 | 136 |
| Connexions par seconde avec 95 % sous 25 ms | 40 | 80 | 80 |
| Navigation : personnes servies avec 95 % des pages sous 500 ms | 25 | 25 (50 personnes : 586 ms) | 50 |
| WebDAV, 400 clients : 95 % des réponses en | 546 ms | 295 ms | 190 ms |
| Discussion, 400 onglets ouverts : 95 % des messages remis en | 8 ms | 7 ms | 21 ms |
| Archives ZIP pour 16 visiteurs à la fois : 95 % prêtes en | 4,9 s | 5,1 s | 4,6 s |

![Navigation selon le nombre de processeurs](../images/capacity/browse-by-cpu.svg)

![Connexions selon le nombre de processeurs](../images/capacity/signin-rate.svg)

Plus de processeurs accélèrent ce qui n'est que du calcul : les connexions et les réponses WebDAV. Ils changent peu de
chose à la navigation, car les photos viennent toujours du même disque à 30 Mo/s. Les connexions plafonnent à 136 par
seconde sur 4 processeurs parce que Tidhold calcule au plus 2 empreintes de mot de passe à la fois
(`Tidhold:Passwords:MaximumConcurrentHashes`). C'est ce qui garde une rafale de connexions dans 512 Mo.

Au-delà de ces rythmes, les premières séries n'ont refusé aucune connexion avec une erreur 503. Les connexions
attendaient, jusqu'à 27 secondes pour 320 demandes par seconde, et les autres requêtes attendaient avec elles. C'est
corrigé (voir la fin de cette page). Désormais, sur le profil de référence, les connexions que le processeur ne peut pas
vérifier reçoivent une 503 avec `Retry-After` au bout de `Tidhold:Passwords:MaximumHashWait` (5 secondes). La
navigation continue pendant la rafale. Pour le vérifier, une personne a affiché un dossier toutes les demi-secondes
pendant chaque rafale :

| Connexions demandées par seconde | 40 | 160 | 320 |
|---|---|---|---|
| Acceptées par seconde, avant la correction | 40 | 63 | 38 |
| Acceptées par seconde, après | 40 | 47 | 43 |
| Acceptées : 95 % en, avant la correction | 67 ms | 11 s | 25 s |
| Acceptées : 95 % en, après | 127 ms | 5,0 s | 5,0 s |
| Refusées avec une 503, après (aucune avant) : 95 % en | aucun refus | 5,0 s | 5,1 s |
| Affichage d'un dossier pendant la rafale : 95 % en, avant la correction | 50 ms | 9,4 s | 6,9 s |
| Affichage d'un dossier pendant la rafale : 95 % en, après | 29 ms | 48 ms | 57 ms |

Pendant une telle rafale, un processeur accepte maintenant environ 45 connexions par seconde au lieu de 63. Le reste de
son temps va aux connexions refusées et aux autres requêtes. Les chiffres à 2 et 4 processeurs du tableau
ci-dessus datent d'avant la correction.

### Mémoire : 256 Mo, 512 Mo, 1 Go, 2 Go

**256 Mo, c'est trop peu.** Un usage léger passe : 25 personnes qui naviguent (232 ms), 40 connexions par seconde,
1 à 4 envois, 10 personnes sur le scénario mixte. Sous une charge plus forte, le système a arrêté Tidhold faute de
mémoire à quatre reprises : à 100 personnes qui naviguent, à 8 envois simultanés, à 8 téléchargements simultanés et à
40 personnes sur le scénario mixte. Le système le relance, mais les requêtes en cours échouent. Donnez au moins 512 Mo
au serveur.

| | 512 Mo | 1 Go | 2 Go |
|---|---|---|---|
| Navigation, 100 personnes : 95 % des pages en | 8,6 s | 263 ms | 338 ms |
| Navigation, 200 personnes : 95 % des pages en | 18 s | 583 ms | 706 ms |
| 16 téléchargements de fichiers de 100 Mo différents à la fois, au total | 34 Mo/s | 426 Mo/s | 1 007 Mo/s |
| Mixte : personnes servies avec 95 % des pages sous 500 ms | 5 | 5 | 80 |
| Mémoire résidente la plus haute de Tidhold | 446 Mo | 400 Mo | 417 Mo |

![Navigation selon la mémoire](../images/capacity/browse-by-memory.svg)

Tidhold ne se sert pas lui-même de la mémoire en plus : il reste entre 400 et 450 Mo sous la plus forte charge. Le
système remplit le reste avec les fichiers lus en dernier. Avec 1 Go, la plupart des photos consultées restent en
mémoire et le disque à 30 Mo/s n'est presque plus lu. Avec 2 Go, les dix fichiers de 100 Mo tiennent aussi, et les
téléchargements partent de la mémoire à la vitesse du processeur.

### Disque : 30 Mo/s, 100 Mo/s, sans limite

| | 30 Mo/s | 100 Mo/s | Sans limite (NVMe) |
|---|---|---|---|
| Navigation, 100 personnes : 95 % des pages en | 8,6 s | 342 ms | 294 ms |
| Navigation, 200 personnes : 95 % des pages en | 18 s | 924 ms | 680 ms |
| 8 envois de 64 Mo à la fois, au total | 36 Mo/s | 84 Mo/s | 258 Mo/s |
| 16 téléchargements de fichiers de 100 Mo différents à la fois, au total | 34 Mo/s | 107 Mo/s | 699 Mo/s |
| Mixte, 80 personnes : 95 % des pages en | 25 s | 423 ms | 403 ms |

![Navigation selon la vitesse du disque](../images/capacity/browse-by-disk.svg)

![Gros fichiers selon la vitesse du disque](../images/capacity/transfer-by-disk.svg)

Le disque est la première limite du profil de référence. À 100 Mo/s, un seul processeur sert 100 personnes qui
naviguent et 80 personnes sur le scénario mixte. Sans limite de disque, envois et téléchargements butent sur le
processeur : un processeur reçoit environ 250 Mo/s et envoie de 700 à 900 Mo/s.

### Réseau : 10, 100 et 1000 Mbit/s

| | 10 Mbit/s | 100 Mbit/s | 1000 Mbit/s |
|---|---|---|---|
| Téléchargements au total (16 à la fois) | 1,4 Mo/s | 13,6 Mo/s | 34,5 Mo/s (disque) |
| Envois au total | 1,4 Mo/s | 14,7 Mo/s | 35,8 Mo/s (disque) |
| Un seul téléchargement d'un fichier en mémoire | 1,4 Mo/s | 14 Mo/s | 114 Mo/s |
| Navigation, 10 personnes : 95 % des pages en | 20,7 s | 120 ms | Non mesuré |

![Téléchargements selon la vitesse du réseau](../images/capacity/download-by-network.svg)

Le réseau ne limite que ce qu'il transporte : les transferts s'arrêtent à la vitesse du lien, comme prévu. Une photo en
pleine taille de 3 Mo met 2,5 secondes à passer sur un lien à 10 Mbit/s. Parcourir un dossier de photos y paraît donc
lent, quel que soit le serveur. Le limiteur utilisé pour les tests jette les paquets dès que sa file de 50 ms est
pleine, ce qui est plus dur que la plupart des vrais liens. À 10 Mbit/s avec 20 personnes ou plus sur le scénario mixte,
1,5 à 5 % des requêtes ont échoué parce que leur connexion a expiré. Les temps de réponse mesurés à 10 et 100 Mbit/s
sont donc pessimistes, les débits restent justes.

Sur une connexion domestique, c'est le débit montant de la box que les visiteurs extérieurs obtiennent en
téléchargement.

## Machines types

Trois machines tirées des mêmes séries, chacune avec toutes ses limites à la fois. Le réseau était bridé à 1 Gbit/s sur
les deux plus grosses.

| | LXC Proxmox (référence) | Petit VPS | NAS ou mini-PC |
|---|---|---|---|
| Processeurs, mémoire, disque | 1, 512 Mo, 30 Mo/s | 1, 1 Go, 150 Mo/s | 4, 4 Go, 150 Mo/s |
| Navigation : personnes servies avec 95 % des pages sous 500 ms | 25 | 100 (339 ms) | 200 (359 ms) |
| Scénario mixte : 95 % des pages pour 80 personnes | 25 s | 480 ms | 464 ms |
| 8 envois à la fois, au total | 36 Mo/s | 125 Mo/s | 118 Mo/s |
| 16 téléchargements à la fois, au total | 34 Mo/s | 146 Mo/s | 146 Mo/s |
| Discussion, 400 onglets ouverts : 95 % des messages remis en | 8 ms | 9 ms | 6 ms |
| Mémoire résidente la plus haute de Tidhold | 446 Mo | 423 Mo | 450 Mo |
| Première limite | Le disque | Le réseau (1 Gbit/s) pour les transferts | Le réseau (1 Gbit/s) pour les transferts |

Le VPS et le NAS transfèrent les gros fichiers à la même vitesse, environ 120 Mo/s, soit ce que porte un lien à
1 Gbit/s. Les quatre processeurs du NAS se voient sur la navigation : il sert deux fois plus de monde. Les scénarios de
connexion, de partage et WebDAV n'ont pas été lancés sur ces deux profils, pour garder une campagne courte. La section
sur les processeurs donne leurs chiffres.

Au-delà de 100 personnes sur le VPS et de 200 sur le NAS, la navigation ralentit alors que le processeur ne travaille
qu'un quart du temps et que le disque lit à peine. Ces tests n'ont pas trouvé ce qui attend. En dessous, les réponses
restent rapides.

## Ce qui cède en premier

| Machine | Première limite | Que changer |
|---------|-----------------|-------------|
| Disque lent (30 Mo/s) et 512 Mo | Les lectures disque, dès que les photos consultées ne tiennent plus en mémoire | 1 Go de mémoire, ou un disque plus rapide |
| Disque rapide, 1 processeur | Le processeur, pour les gros transferts (environ 250 Mo/s reçus, 800 Mo/s envoyés) et pour les connexions (environ 70 par seconde) | Plus de processeurs |
| Réseau lent | Le réseau, pour les transferts et les photos en pleine taille | Rien côté serveur |
| 256 Mo de mémoire | La mémoire : le système arrête Tidhold sous la charge | Au moins 512 Mo |

Aucune série n'a buté sur un verrou SQLite : le journal ne montrait aucune erreur `database is locked` dans les profils
dont le journal a été gardé (tous sauf l'endurance et le profil à 100 Mo/s, dont le script de test a perdu le journal).

## Mesurer sa propre machine

### Processeur

Cette commande est présente dans toute installation Debian. Elle calcule des empreintes sur un cœur pendant 3 secondes :

```sh
openssl speed -seconds 3 -bytes 16384 sha512
```

Lisez le dernier nombre de la dernière ligne, en milliers d'octets par seconde. La machine de test, bridée à un
processeur, donne environ 815 000 (815 Mo/s). Un processeur qui donne la moitié calcule les empreintes de mots de passe
et les archives à peu près deux fois moins vite. Divisez alors par deux les chiffres de connexions et de transferts
ci-dessus. Les chiffres de disque et de mémoire ne changent pas.

### Disque

Lancez ces commandes dans le dossier des données (`/var/lib/tidhold` par défaut), quand le serveur est calme. Elles
écrivent puis relisent 1 Go sans passer par le cache de fichiers du système, puis effacent le fichier :

```sh
cd /var/lib/tidhold
dd if=/dev/zero of=ddtest bs=1M count=1024 oflag=direct status=progress
dd if=ddtest of=/dev/null bs=1M iflag=direct status=progress
rm ddtest
```

`fio` donne une image plus proche de la navigation dans les photos, qui lit beaucoup de fichiers de quelques mégaoctets :

```sh
apt install fio
fio --name=photos --directory=/var/lib/tidhold --rw=randread --bs=1M --size=1G --direct=1 --runtime=30 --time_based
rm /var/lib/tidhold/photos.0.0
```

Comparez ensuite avec les tableaux ci-dessus. Un disque à 30 Mo/s correspond au profil de référence, un disque à
100 Mo/s au profil à 100 Mo/s.

## Ce qui n'a pas été mesuré

- **Le chiffrement par le proxy**, comme dit plus haut.
- **Les aperçus Office**, qui demandent LibreOffice.
- **Un processeur plus lent.** Les chiffres viennent d'un cœur de processeur récent. Voyez la commande plus haut.
- **Le swap.** Les conteneurs n'en avaient pas. Avec du swap, un serveur à court de mémoire ralentit au lieu d'être
  arrêté.
- **Plus de 100 comptes et 400 onglets de discussion.** La discussion n'a jamais ralenti dans ces limites, la sienne est
  donc au-dessus.
- **De vrais téléphones et navigateurs.** k6 envoie les mêmes requêtes que l'interface web, mais il n'affiche pas les
  pages et ne décode pas les photos.

## Corrections faites pendant ces tests

- **Les gros envois pouvaient faire arrêter le serveur faute de mémoire.** Sur le profil de référence, après des
  navigations et des connexions, deux envois de 64 Mo à la fois remplissaient les 512 Mo de données en attente du disque
  à 30 Mo/s, et le système arrêtait Tidhold. Tidhold attend désormais le disque tous les 8 Mo d'un envoi
  (`Tidhold:Files:FlushToDiskBytes`). Un envoi ne retient donc pas plus que cela en mémoire en attendant le disque. Les
  mêmes séries se sont ensuite déroulées sans erreur.
- **Un envoi interrompu était journalisé comme une erreur du serveur.** Un client qui partait au milieu d'un envoi (un
  téléphone qui perd le réseau, par exemple) laissait une erreur dans le journal, comptée dans l'alerte d'erreurs de
  l'administrateur. Il reçoit maintenant une réponse 400, sans erreur journalisée.
- **Une rafale de connexions n'était jamais refusée et bloquait toutes les autres requêtes.** Deux causes s'ajoutaient.
  L'attente d'un calcul d'empreinte ne commençait qu'une fois la connexion entrée dans le verrou de son compte. Ces
  verrous ne laissent passer qu'une connexion par compte à la fois, si bien que cette attente ne s'épuisait jamais. Les
  autres connexions s'entassaient dans les verrous, sans limite. Ensuite, les calculs tournaient sur les threads du pool
  de .NET, qui n'en garde que deux ou trois sur un processeur. Quand les deux calculaient, toutes les autres requêtes
  patientaient dans sa file, jusqu'à 3 500 tâches. L'attente compte maintenant dès l'arrivée de la connexion, et chaque
  calcul tourne sur un thread à lui (ADR 0043).

## Relancer les tests

`scripts/Test-Load.ps1` compile le serveur, le démarre dans un conteneur avec les limites choisies, crée les comptes,
vérifie que chaque limite s'applique, lance les scénarios de `tests/load` et écrit les résultats sous
`<ARTIFACTS_ROOT>/Tidhold/load/<profil>`. Il lui faut Docker. Par exemple le profil de référence, puis une vérification
rapide :

```powershell
./scripts/Test-Load.ps1 -ProfileName reference -Cpus 1 -MemoryMegabytes 512 -DiskMegabytesPerSecond 30
./scripts/Test-Load.ps1 -ProfileName smoke -Quick
```

`scripts/Render-CapacityCharts.ps1` dessine les graphiques de cette page à partir de ces résultats. Aucun des deux
scripts ne fait partie de `verify.ps1` : un profil complet prend une trentaine de minutes.
