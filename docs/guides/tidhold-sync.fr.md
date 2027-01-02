# Synchroniser vos dossiers avec Tidhold Sync

[Documentation](../README.fr.md) · [English version](tidhold-sync.md)

Tidhold Sync garde des dossiers de votre ordinateur identiques à vos fichiers Tidhold. Vous y travaillez comme dans
n'importe quels autres, même sans connexion. Les changements partent tout seuls, et ceux de vos autres
appareils arrivent de la même façon. L'application existe pour Windows et pour Linux.

> Tidhold Sync est encore à l'essai. Commencez avec un dossier de copies, pas avec le seul exemplaire de vos fichiers.
> Une synchronisation ne remplace pas une sauvegarde : un fichier supprimé d'un côté l'est aussi de l'autre.

![L'écran principal de Tidhold Sync](../images/sync/main.fr.png)

## Installer l'application

Les fichiers se trouvent sur la page de la
[dernière version](https://github.com/curvecoder/Tidhold/releases/latest). Il n'y a pas besoin d'être administrateur
de l'ordinateur.

### Sous Windows

1. Téléchargez `TidholdSync-win-x64-Setup.exe` et ouvrez-le.
2. Windows peut afficher un avertissement, car l'installateur n'a pas de certificat payant. Pour continuer, cliquez sur
   **Informations complémentaires**, puis sur **Exécuter quand même**.

L'application s'installe pour vous seul, dans `%LOCALAPPDATA%\TidholdSync`, et apparaît dans le menu Démarrer.

### Sous Linux

1. Téléchargez `TidholdSync-linux-x64.AppImage` et rangez-le dans un dossier à vous, par exemple `~/Applications`. Il
   doit pouvoir y rester : c'est ce fichier que les mises à jour remplacent.
2. Rendez-le exécutable, puis lancez-le :

   ```sh
   chmod +x ~/Applications/TidholdSync-linux-x64.AppImage
   ~/Applications/TidholdSync-linux-x64.AppImage
   ```

Si le message `Cannot mount AppImage` apparaît, il manque FUSE. Sous Ubuntu 24.04 et Debian 13, installez le paquet
`libfuse2t64`. Sous des versions plus anciennes, il s'appelle `libfuse2`.

Certains bureaux, dont GNOME, n'affichent pas d'icône près de l'horloge. Relancez alors l'application pour retrouver sa
fenêtre.

### Vérifier le fichier téléchargé

Cette étape est facultative. Le fichier `SHA256SUMS.txt` de la même page donne l'empreinte de chaque fichier. Comparez-la
à celle que vous obtenez avec `Get-FileHash` sous Windows ou `sha256sum` sous Linux. La
[page d'installation du serveur](../operations/installation.fr.md) explique comment vérifier la signature de cette
liste.

## Relier l'ordinateur à votre compte

![L'écran de connexion](../images/sync/sign-in.fr.png)

1. Dans Tidhold, ouvrez **Mon compte**, puis la partie **Mots de passe d'application**. Créez un mot de passe pour cet
   ordinateur. Vous pouvez le limiter à un dossier : seul ce dossier sera synchronisé. Si cette partie n'apparaît pas,
   demandez à l'administrateur d'activer WebDAV.
2. Dans Tidhold Sync, indiquez l'adresse de Tidhold, votre nom d'utilisateur et ce mot de passe.
3. Choisissez le dossier de l'ordinateur.
4. Laissez **Dossier dans Tidhold** vide pour suivre tous vos fichiers, ou indiquez le seul dossier à suivre.
5. Cliquez sur **Relier**.

Si un autre de vos ordinateurs a déjà des exclusions, elles s'affichent. Laissez-les cochées pour les reprendre ici, puis
cliquez de nouveau sur **Relier**. Voir
[Avoir les mêmes exclusions sur plusieurs ordinateurs](#avoir-les-mêmes-exclusions-sur-plusieurs-ordinateurs).

### Si le dossier contient déjà des fichiers

Tidhold Sync compare les deux côtés et télécharge ce qui manque à l'ordinateur. Pour le reste, à vous de choisir sous
**Fichiers déjà présents dans le dossier** :

- **Garder les deux versions d'un fichier différent :** les fichiers présents seulement sur l'ordinateur partent vers
  Tidhold, et un fichier différent des deux côtés est gardé en double. Choisissez cette option quand les deux dossiers se
  complètent.
- **Donner raison à Tidhold :** la version de Tidhold remplace celle de l'ordinateur, qui va dans la corbeille de
  l'ordinateur. Les fichiers présents seulement sur l'ordinateur ne bougent pas. À la fin de la comparaison, la page
  **À vérifier** indique combien il y en a. Vous pouvez alors les envoyer, les garder sans les synchroniser ou les mettre à
  la corbeille. Choisissez cette option pour une ancienne copie de vos fichiers ou un ordinateur que vous reliez de nouveau.

Un fichier
identique n'est pas téléchargé : le serveur donne l'empreinte de son contenu, et l'ordinateur la compare à la sienne. Si vos
deux disques étaient déjà la copie l'un de l'autre, les relier ne fait donc rien circuler de nouveau.

Vous pouvez choisir un disque entier, comme `D:\`. La corbeille du système et les dossiers que Windows ou Linux y gardent
sont laissés de côté. Le disque de Windows, qui contient aussi votre dossier personnel, est refusé.

## Synchroniser d'autres dossiers

![Les dossiers synchronisés](../images/sync/folders.fr.png)

Le dossier choisi au départ est le dossier principal. Sauf si vous avez choisi un dossier de Tidhold, il suit tous vos
fichiers, et chaque nouveau dossier créé dans Tidhold y arrive. Pour qu'il n'en suive qu'un, cliquez sur **Modifier** et
choisissez-le. Vous pouvez ajouter d'autres dossiers, qui restent à leur place sur l'ordinateur. Par exemple, `D:\Photos` peut suivre le dossier `Photos` de Tidhold.

1. Ouvrez **Dossiers**, cliquez sur **Ajouter un dossier** et choisissez un dossier de l'ordinateur.
2. Choisissez le dossier de Tidhold qui va avec, ou écrivez un nouveau nom pour le créer.
3. Décochez les dossiers et les fichiers à laisser de côté, puis cliquez sur **Enregistrer**. La liste montre ce qui se
   trouve sur l'ordinateur et dans Tidhold. Ce que vous décochez n'est jamais envoyé.

![L'ajout d'un dossier, avec une base de mots de passe décochée](../images/sync/new-folder.fr.png)

Les fichiers peuvent exister d'un seul côté. Pour amener sur l'ordinateur un dossier présent seulement dans Tidhold,
choisissez un dossier vide à la première étape.

Un dossier ajouté n'est plus mis à jour dans le dossier principal, pour ne pas avoir deux fois les mêmes fichiers. La
copie qui s'y trouvait déjà reste en place : vous pouvez la supprimer, cela ne change rien dans Tidhold.

**Un dossier peut en contenir un autre déjà synchronisé.** Chacun garde alors ses fichiers : celui du dessus laisse de côté
ce que l'autre synchronise, et sa case est grisée. Deux liaisons ne peuvent pas avoir exactement le même dossier.

**Pour un seul fichier**, comme une base de mots de passe, cliquez sur **Ajouter un fichier**. S'il n'existe que dans
Tidhold, passez par **Ajouter un dossier** et cliquez sur le fichier dans la liste. Le reste de son dossier n'est ni lu
ni envoyé.

Le menu de chaque ligne permet de faire évoluer une liaison à tout moment :

- **Modifier :** changez l'emplacement, le dossier de Tidhold ou ce qui est laissé de côté. Pour changer d'emplacement,
  déplacez d'abord les fichiers, puis indiquez le nouveau dossier : rien n'est envoyé ni téléchargé de nouveau.
- **Mettre en pause :** les autres dossiers continuent. La pause prend fin au prochain démarrage de l'application.
- **Retirer :** le dossier n'est plus synchronisé, et ses fichiers restent des deux côtés. Les autres dossiers
  continuent de le laisser de côté. Pour l'y retrouver, cochez-le de nouveau en modifiant l'un d'eux. Vous
  pouvez aussi retirer le dossier principal, tant qu'il en reste un autre. Un
  dossier ajouté ensuite pourra de nouveau suivre tous vos fichiers, si vous laissez **Dossier dans Tidhold** vide.

## Synchroniser ce qu'on partage avec vous

Un dossier ou un fichier qu'une autre personne partage avec vous peut aussi se retrouver sur votre ordinateur.

1. Ouvrez **Dossiers**, cliquez sur **Ajouter un dossier** et choisissez un dossier vide de l'ordinateur.
2. Dans **Où dans Tidhold**, choisissez le partage. Le nom de son propriétaire est indiqué entre parenthèses. Ce choix
   n'apparaît que si quelqu'un partage quelque chose avec vous.
3. Laissez **Dossier dans Tidhold** vide pour suivre tout le partage, ou choisissez l'un de ses dossiers. Cliquez ensuite
   sur **Enregistrer**.

![Le choix d'un dossier partagé en lecture seule](../images/sync/new-share.fr.png)

Ce qui se passe ensuite dépend de ce que le propriétaire vous permet :

- **Vous pouvez modifier :** les changements circulent dans les deux sens. Les fichiers que vous ajoutez comptent dans
  l'espace du propriétaire.
- **Vous pouvez seulement lire :** vous recevez les changements, sans jamais rien envoyer. Un fichier que vous supprimez
  revient. Un fichier que vous modifiez ou ajoutez reste sur votre ordinateur, et la page **À vérifier** le signale. Si
  le propriétaire vous permet plus tard de modifier, ces fichiers seront envoyés : supprimez avant ceux que vous
  préférez garder pour vous.

Si le propriétaire renomme ou déplace le dossier, la synchronisation continue. S'il arrête le partage, elle s'arrête
aussi, et votre copie reste sur l'ordinateur. Quand un fichier partagé seul change de nom, retirez la liaison puis
ajoutez-la de nouveau.

Avec un mot de passe d'application limité à un dossier, les partages ne sont pas proposés. Après une coupure, l'envoi d'un
gros fichier vers un partage reprend du début.

## Libérer de la place sur l'ordinateur

Tidhold Sync garde les vrais fichiers, entiers et utilisables sans connexion. Un dossier synchronisé prend donc la même
place que dans Tidhold. Pour garder des fichiers dans Tidhold sans les avoir sur l'ordinateur, décochez-les d'abord, puis
supprimez-les de l'ordinateur. Supprimés sans avoir été décochés, ils le seraient aussi dans Tidhold.

Ce choix est gardé quand vous renommez un dossier situé au-dessus. En revanche, si vous renommez l'élément décoché
lui-même, il est pris pour un nouveau : décochez-le de nouveau.

## Laisser de côté des fichiers ou des dossiers selon leur nom

Pour laisser la même chose de côté partout, ouvrez **Dossiers > Modifier** et utilisez les **Filtres d'exclusion**. Choisissez **Fichiers** ou
**Dossiers**, écrivez un nom ou un motif, puis cliquez sur **Ajouter** :

| Filtre | Ce qui est laissé de côté |
|---|---|
| Fichiers, `*.tmp` | Tous les fichiers qui se terminent par `.tmp`. Un dossier portant ce nom reste synchronisé |
| Dossiers, `node_modules` | Tous les dossiers de ce nom avec leur contenu, où qu'ils soient |
| Dossiers, `/build` | Seulement le dossier `build` du premier niveau |

`*` remplace plusieurs caractères et `?` un seul. Les majuscules ne comptent pas. Un filtre qui commence par un dossier,
comme `travail/*.key`, suit ce dossier quand vous le renommez. Un nouveau dossier reprend les filtres du dossier
principal qui sont de simples noms. Vous pouvez les retirer. Si vous retirez un filtre, les deux côtés sont de nouveau comparés et rien n'est
supprimé.

À l'enregistrement, l'application indique combien de fichiers exclus à l'instant se trouvent encore dans Tidhold :

- **Garder dans Tidhold :** ils restent des deux côtés, mais une modification faite d'un côté ne passe plus à l'autre.
- **Mettre à la corbeille de Tidhold :** seules les copies de Tidhold partent. Ce qui y a été ajouté ou modifié entre-temps reste. Les fichiers de cet ordinateur restent. Un
  autre ordinateur qui les synchronise supprime aussi sa copie, sauf s'il les exclut lui-même.

Des milliers de fichiers peuvent mettre une heure à partir. Pendant ce temps, vous pouvez mettre en pause ou exclure autre
chose. Les autres changements de dossiers attendent leur tour, et un message vous le dit. **Arrêter** interrompt l'envoi,
que vous pouvez reprendre ensuite.

La question vaut aussi pour ce que vous décochez dans la liste. Elle n'est jamais posée pour les fichiers que d'autres
partagent avec vous, ni pour ce que vous aviez déjà exclu.

### Avoir les mêmes exclusions sur plusieurs ordinateurs

Chaque ordinateur indique à Tidhold ce qu'il exclut d'un dossier. Seul votre compte peut lire cette liste, même si le
dossier est partagé. Rien n'est repris d'un autre ordinateur sans votre accord :

- Quand vous reliez ou ajoutez un dossier, les exclusions de vos autres ordinateurs s'affichent. Cliquez sur **Reprendre
  ici** : elles s'ajoutent aux listes de la page, où vous pouvez en retirer avant d'enregistrer.
- Si un autre ordinateur exclut autre chose plus tard, la page **Dossiers** vous le signale. **Voir** ouvre le dossier pour
  regarder de quoi il s'agit. **Ignorer** masque le message jusqu'au prochain changement.

Pour savoir si vos ordinateurs ont les mêmes exclusions, ouvrez **Dossiers > Modifier** :

![Exclusions d'un dossier comparées à celles de deux autres ordinateurs](../images/sync/compared.fr.png)

- **Mêmes exclusions que…** : les deux listes sont identiques.
- **Exclusions différentes de…** : la page montre ce qui n'est exclu que là-bas, puis ce qui ne l'est qu'ici. Cliquez sur
  **Tout afficher** si la liste est longue.
- La date indique quand chaque ordinateur a confirmé sa liste pour la dernière fois. Un ordinateur éteint depuis longtemps
  a peut-être une vieille liste.

La comparaison tient compte de vos changements avant même que vous les enregistriez.

Pour ne plus avoir à choisir, cochez **Garder les mêmes exclusions sur mes ordinateurs** dans **Dossiers > Modifier**, sur
chacun des ordinateurs concernés. La liste de chaque ordinateur s'ajoute à celle des autres, et tous ont alors la même. Ensuite, un
changement fait sur l'un arrive sur les autres en un quart d'heure au plus. Un ordinateur où la case n'est pas cochée garde
sa propre liste. Un portable au petit disque peut donc exclure plus de choses que les autres.

Exclure davantage ne supprime jamais de fichier. Si vous retirez une exclusion, les fichiers reviennent sur les ordinateurs
qui la suivent. La commande sans fenêtre ne participe pas à cet échange.

## Entre Linux et Windows

Linux accepte des noms que Windows ne peut pas enregistrer. Rien n'est perdu ni écrasé : ces fichiers restent où ils
sont, et la page **À vérifier** les signale.

- **Caractères refusés par Windows :** `< > : " | ? *`, un point ou un espace à la fin, ou un nom réservé comme `CON`. Par
  défaut, Tidhold refuse aussi ces noms, même quand le serveur tourne sous Linux. Le fichier reste donc sur l'ordinateur
  Linux. Renommez-le pour qu'il parte.
- **Noms qui ne diffèrent que par les majuscules**, comme `Photo.jpg` et `photo.jpg` : Tidhold et les ordinateurs Linux
  gardent les deux. Un ordinateur Windows n'en reçoit qu'un. Renommez l'un des deux sous Linux ou dans Tidhold pour les
  avoir partout. La règle est la même pour deux dossiers : l'un arrive avec son contenu, l'autre reste entièrement dans
  Tidhold.

## Suivre la synchronisation

![Une synchronisation en cours](../images/sync/moving.fr.png)

L'écran principal montre le nombre de fichiers et le volume déjà transférés, le fichier en cours, la vitesse et le temps
restant. Au début, il affiche **Comparaison des fichiers…** sans pourcentage : le total n'est connu qu'une fois les deux
côtés comparés.

Quand vous synchronisez plusieurs dossiers, ils avancent en même temps, chacun un fichier à la fois. Les chiffres du haut
les additionnent. En dessous, chaque dossier qui envoie ou reçoit des fichiers a sa propre ligne, avec son fichier en cours.
La page **Dossiers** montre aussi où en est chacun.

![Deux dossiers qui envoient des fichiers en même temps](../images/sync/moving-folders.fr.png)

Ajouter, modifier ou retirer un dossier n'arrête pas ceux qui n'ont rien en commun avec lui. S'il prend des fichiers à un
autre dossier ou lui en rend, cet autre dossier s'arrête un instant, puis compare de nouveau ses fichiers. Ceux qui sont
déjà envoyés ne repartent pas. C'est toujours le cas d'un dossier principal qui suit tous vos fichiers.

Les copies passent en premier. Viennent ensuite les suppressions, que la page compte à part : « 3 508 suppressions sur
14 032 ». S'il y en a des milliers, comptez plusieurs minutes.

En dessous, **Changements récents** liste les derniers fichiers envoyés, reçus ou supprimés. Pendant une grosse
synchronisation, vous pouvez cliquer sur **Masquer** : la liste disparaît et n'est plus mise à jour. **Afficher** la fait
revenir avec les derniers changements.

Quand un dossier est renommé ou déplacé dans Tidhold, il l'est aussi sur l'ordinateur, sans nouveau téléchargement. Si vous
veniez d'ajouter un fichier à son ancien emplacement, ce fichier y reste et part de là.

Un fichier nouveau ou modifié part, ou arrive, quelques secondes après la fin de son écriture, quelle que soit la taille du
dossier. Un fichier qui change souvent, comme un journal, est envoyé moins souvent, environ une fois par minute, et seulement
pendant une pause de l'écriture.

Un déplacement ou une suppression prend un peu plus de temps, jusqu'à une minute environ. Tidhold Sync compare d'abord les
deux côtés, pour distinguer l'un de l'autre et compter ce qui serait supprimé. Les nouveaux fichiers attendent aussi, car
l'un d'eux peut être celui qui a été déplacé. Après chaque comparaison, il se repose un moment, plus longtemps si le dossier
est gros. Pour ne pas attendre, cliquez sur **Synchroniser maintenant**. Une fois par heure, il relit tout le dossier par
sécurité.

Tidhold Sync repère un fichier modifié à sa taille et à sa date. Quelques rares programmes écrivent dans un fichier sans
changer ni l'une ni l'autre, comme VeraCrypt avec ses réglages d'origine. Ces modifications passent inaperçues : réglez le
programme pour qu'il mette la date à jour.

Fermer la fenêtre n'arrête rien. Tidhold Sync continue derrière son icône, près de l'horloge. Pour l'arrêter vraiment,
choisissez **Quitter** dans le menu de cette icône ou dans les réglages.

## Quand un fichier demande votre avis

![Les fichiers à vérifier](../images/sync/review.fr.png)

L'écran **À vérifier** réunit trois situations :

- **Modifiés des deux côtés.** Le même fichier a changé sur deux appareils avant qu'ils ne se synchronisent. Les deux
  versions sont là, et le nom de la seconde contient `conflict`, l'ordinateur et la date. Ouvrez-les, puis choisissez
  celle à garder, ou **Garder les deux**. La version que vous écartez va dans la corbeille.
- **Suppressions en attente.** Beaucoup de fichiers ont disparu d'un coup, ou un fichier que vous synchronisez seul.
  Tidhold Sync s'arrête et vous demande quoi faire, comme expliqué plus bas.
- **Non synchronisés.** Ces fichiers sont rangés par dossier. Ouvrez un dossier pour voir la raison sous le nom de chaque
  fichier. Le plus souvent, il est ouvert dans un autre programme ou le disque est plein. Quatre cas demandent une explication :
  - **Un lien vers un autre emplacement.** Tidhold Sync ne suit pas les liens symboliques. Le fichier vers lequel le lien
    pointe est synchronisé s'il se trouve lui aussi dans le dossier.
  - **Un nom avec des caractères non permis.** Certains ne se voient pas, par exemple quand une étoile ou un accent a été
    mal converti. Renommez le fichier et il partira à la synchronisation suivante.
  - **Un fichier trop gros.** Tidhold refuse par défaut les fichiers de plus de 10 Gio. Un administrateur peut relever
    `Tidhold:Files:MaximumUploadBytes` dans les réglages.
  - **Un dossier qui porte le nom d'un fichier du serveur.** Ce dossier contient aussi des éléments que vous avez exclus.
    Tidhold Sync ne le renomme pas tout seul, car ces éléments pourraient alors partir vers le serveur. Renommez le dossier
    ou le fichier.

### Régler beaucoup de conflits d'un coup

![De nombreux fichiers modifiés des deux côtés](../images/sync/conflicts.fr.png)

Dès qu'il y a plusieurs conflits, **Régler tous les conflits d'un coup** apparaît au-dessus de la liste. Si vous
synchronisez plusieurs dossiers, choisissez-en un ou tous. Choisissez ensuite ce que vous gardez : les originaux, les copies ou les deux versions. L'application annonce le nombre
de fichiers concernés et vous demande de confirmer. Les versions écartées vont dans la corbeille de l'ordinateur.

Un fichier ouvert dans un autre programme, ou qui vient de changer, reste dans la liste. Il n'est pas touché.

### Exclure ou ignorer des fichiers non synchronisés

![Des fichiers non synchronisés, rangés par dossier](../images/sync/problems.fr.png)

Cochez un dossier entier ou seulement quelques fichiers, puis choisissez :

- **Exclure** les laisse définitivement de côté. L'application vous montre d'abord la liste et vous demande de confirmer,
  car un dossier est exclu avec tout son contenu, y compris les fichiers qui se synchronisaient bien. Si Tidhold en garde
  une copie, elle vous propose de la mettre à la corbeille. Dans **Dossiers > Modifier**, ces éléments apparaissent
  décochés. Pour revenir en arrière, retirez-y le filtre correspondant.
- **Ignorer** les retire seulement de la liste. L'application réessaie à chaque synchronisation, et un fichier ignoré part
  dès que l'obstacle disparaît. Si un autre problème l'empêche de partir, il revient dans la liste. **Afficher de nouveau**
  fait revenir tous les fichiers ignorés.

Le bouton au bout de chaque ligne ouvre le dossier sur l'ordinateur. Un fichier synchronisé seul peut être ignoré, mais
pas exclu : retirez-le plutôt dans **Dossiers**. De même, si deux noms ne diffèrent que par les majuscules, l'application
refuse d'exclure l'un des deux, car l'autre serait exclu aussi.

### Répondre à des suppressions en attente

![Des suppressions en attente](../images/sync/deletions.fr.png)

Tidhold Sync indique de quel côté les fichiers ont disparu, combien il y en a et dans quels dossiers. S'il en manque des deux
côtés, chaque côté a sa ligne. Rien ne change tant que vous n'avez pas choisi, pas
même les autres fichiers de ce dossier. Vos autres dossiers synchronisés continuent.

- **Remettre :** les fichiers sont de nouveau envoyés dans Tidhold, ou téléchargés sur l'ordinateur. C'est le bon choix
  après une erreur.
- **Garder sans synchroniser :** les fichiers restent là où ils sont encore, et leur dossier est décoché. Ils n'ont plus
  de copie de l'autre côté. Vous pourrez cocher ce dossier plus tard avec **Dossiers > Modifier**.
- **Supprimer aussi :** les fichiers sont supprimés de l'autre côté. Ils vont dans la corbeille.

Un seul clic suffit. Tidhold Sync termine la comparaison en cours, puis applique votre réponse et montre où il en est. Si
d'autres fichiers disparaissent entre-temps, il vous présente la nouvelle liste et vous repose la question.

Le deuxième choix n'est pas proposé pour un fichier synchronisé seul, ni quand trop de dossiers différents sont
concernés.

### Répondre pour des fichiers protégés

Dans un [dossier protégé](protected-folders.fr.md), les changements faits sur l'ordinateur sont défaits tout seuls. S'il y en a
beaucoup d'un coup, Tidhold Sync vous demande d'abord votre avis, car un programme est peut-être en cause.

## Retrouver un fichier supprimé ou remplacé

- **Supprimé ou remplacé par la synchronisation sur cet ordinateur :** il reste 30 jours dans `.tidhold-sync/trash`, un
  dossier caché à l'intérieur de chaque dossier synchronisé.
- **Supprimé sur le serveur :** ouvrez la **Corbeille** de Tidhold et cliquez sur **Restaurer**.
- **Remplacé sur le serveur :** ouvrez les **Versions** du fichier dans Tidhold.

## Régler l'application

![Les réglages](../images/sync/settings.fr.png)

- **Démarrer Tidhold Sync à l'ouverture de la session :** l'application démarre alors sans montrer sa fenêtre.
- **Afficher la fenêtre avec la carte graphique :** à essayer si la fenêtre est lente. L'application occupe alors environ
  deux fois plus de mémoire. Ce choix est pris en compte au prochain démarrage de Tidhold Sync.
- **Demander avant de supprimer plus de :** le nombre de fichiers et la part du dossier à partir desquels Tidhold Sync
  attend votre accord. Si vous augmentez ces limites, elles comptent aussi pour les suppressions déjà en attente, qui
  peuvent alors se faire sans autre question.
- **Dossier de travail :** Tidhold Sync y note les fichiers qu'il connaît. **Déplacer** permet de le mettre sur un autre
  disque.
- **Version :** l'application cherche une mise à jour une fois par jour. Quand il y en a une, le bouton **Installer la
  version** apparaît dans la barre latérale. Tidhold Sync se ferme proprement, s'installe et redémarre. Une mise à jour
  que la clé de publication de Tidhold n'a pas signée est refusée.
- **Ne plus synchroniser :** l'ordinateur oublie votre compte. Vos fichiers restent des deux côtés.

La recherche des mises à jour se fait auprès de GitHub, qui voit donc l'adresse IP de votre ordinateur. Pour l'éviter,
mettez `CheckUpdates` à `false`. Ce réglage et tous les autres sont décrits dans
[Réglages de Tidhold Sync](../sync-configuration.fr.md).

## Synchroniser un ordinateur sans écran

L'archive `tidhold-sync-<version>-linux-x64.tar.gz` contient le même moteur sans fenêtre. Une archive `linux-arm64`
existe aussi. Installez-la dans un dossier à vous, puis reliez l'ordinateur :

```sh
mkdir -p ~/.local/lib/tidhold-sync
tar -xzf tidhold-sync-<version>-linux-x64.tar.gz -C ~/.local/lib/tidhold-sync
~/.local/lib/tidhold-sync/tidhold-sync connect https://<votre domaine> <nom d'utilisateur> ~/Tidhold
```

Le mot de passe d'application est demandé ensuite, et ne s'affiche pas.

Pour synchroniser d'autres dossiers, un seul fichier, ou laisser quelque chose de côté :

```sh
tidhold-sync add ~/Photos Photos --without Brouillons
tidhold-sync add ~/Documents Papiers --file "Mots de passe.kdbx"
tidhold-sync leave-out ~/Photos Brouillons/2025
tidhold-sync leave-out ~/Photos --files-like "*.tmp" --folders-like Exports --trash-in-tidhold
tidhold-sync change ~/Photos /mnt/disque/Photos
tidhold-sync remove ~/Photos
tidhold-sync list
```

Pour suivre ce que quelqu'un partage avec vous, affichez d'abord les partages, puis reprenez le nom indiqué. `/` désigne
tout le partage :

```sh
tidhold-sync shares
tidhold-sync add ~/Recettes / --share "Recettes (Paul)"
```

Arrêtez la synchronisation avant ces commandes, puis relancez-la. Quand beaucoup de fichiers ont disparu d'un côté, le
programme s'arrête et affiche les trois commandes possibles : supprimer aussi, remettre ou garder sans synchroniser.

Pour que la synchronisation tourne en permanence, créez `~/.config/systemd/user/tidhold-sync.service` :

```ini
[Unit]
Description=Tidhold Sync

[Service]
ExecStart=%h/.local/lib/tidhold-sync/tidhold-sync run
Restart=on-failure
RestartSec=30

[Install]
WantedBy=default.target
```

Puis lancez :

```sh
systemctl --user enable --now tidhold-sync
loginctl enable-linger
```

La dernière commande garde le service en marche quand vous n'êtes pas connecté. Cette version ne se met pas à jour toute
seule : arrêtez le service, remplacez les fichiers par ceux de la nouvelle archive, puis relancez-le.

Si le mot de passe d'application a été révoqué, créez-en un autre dans Tidhold, puis donnez-le avec
`tidhold-sync password`.

N'utilisez pas l'application et `tidhold-sync` en même temps sur le même compte : le second qui démarre s'arrête et le
signale.

## Retrouver un ordinateur réinstallé

L'application sauvegarde dans votre compte Tidhold vos dossiers reliés, vos exclusions et les réglages de la fenêtre, après
chaque changement. Elle n'envoie jamais le mot de passe. La date de la dernière sauvegarde est affichée dans les
**Réglages**, sous **Sauvegarder cet ordinateur dans Tidhold**. Décochez cette case pour arrêter : la sauvegarde existante
est alors effacée.

Pour tout reprendre après une réinstallation :

1. Installez Tidhold Sync, puis indiquez le serveur, votre nom d'utilisateur et un mot de passe d'application.
2. Cliquez sur **Retrouver un ordinateur sauvegardé** et choisissez l'ordinateur.
3. Vérifiez où va chaque dossier. Décochez ceux que vous ne voulez pas : ils ne seront pas copiés ici, même avec un
   dossier qui les contient.
4. Cliquez sur **Relier ces dossiers**.

![Dossiers d'un ordinateur sauvegardé, prêts à être reliés](../images/sync/restore.fr.png)

Les fichiers déjà présents sont comparés à ceux de Tidhold. Rien n'est supprimé, et si deux versions diffèrent, vous gardez
les deux. Si un dossier ne peut pas être relié, les autres le sont quand même et l'application vous dit pourquoi.

Vous pouvez aussi reprendre les dossiers d'un autre ordinateur, même s'il n'a pas le même système : choisissez alors un
nouvel emplacement pour chacun. L'ancien ordinateur n'est pas modifié.

- Tidhold garde la sauvegarde d'un ordinateur pendant un an après son dernier signe de vie, sauf si votre administrateur a
  changé cette durée.
- Un mot de passe d'application limité à un dossier ne permet pas cette sauvegarde.
- La commande `tidhold-sync` ne fait pas de sauvegarde.

Le dossier des réglages lui-même, `%APPDATA%\tidhold-sync` sous Windows et `~/.config/tidhold-sync` sous Linux, ne peut pas
être synchronisé : une ancienne version pourrait remplacer les réglages en cours.

## Désinstaller

1. Dans les réglages, cliquez sur **Ne plus synchroniser**, puis sur **Oublier**.
2. Sous Windows, désinstallez **Tidhold Sync** depuis les **Applications installées**. Sous Linux, décochez le démarrage
   avec la session, quittez l'application et supprimez le fichier AppImage.
3. Dans Tidhold, révoquez le mot de passe d'application de cet ordinateur.

Le dossier synchronisé reste en place, avec tous ses fichiers. Vous pouvez supprimer ce que Tidhold Sync gardait pour
lui : `%LOCALAPPDATA%\tidhold-sync` et `%APPDATA%\tidhold-sync` sous Windows, `~/.local/share/tidhold-sync` et
`~/.config/tidhold-sync` sous Linux.

## En cas de problème

| Ce que vous voyez | Ce qu'il faut faire |
|---|---|
| **Le serveur ne répond pas** | Rien à faire si la coupure est passagère : Tidhold Sync réessaie tout seul. Sinon, vérifiez que Tidhold s'ouvre dans le navigateur. |
| **Le serveur limite les envois** | Rien à faire. Le serveur fait patienter de temps en temps les très grosses synchronisations, et l'envoi reprend à l'heure affichée. Si cela arrive souvent, un administrateur peut relever `Tidhold:RateLimiting:SyncPermitLimit` dans les réglages de Tidhold. |
| **Mot de passe d'application refusé** | Créez-en un nouveau dans Tidhold, pour le même dossier, et donnez-le dans les réglages. |
| **Dossier introuvable** | Rebranchez le disque, ou remettez le dossier à sa place. Rien n'est supprimé en attendant. |
| **Dossier d'un autre ordinateur** | Un autre logiciel de synchronisation a sans doute copié tout le dossier, avec la marque que Tidhold Sync y laisse. Si le dossier est bien le vôtre, cliquez sur **Reprendre ce dossier** dans **Dossiers** : les fichiers sont comparés de nouveau et rien n'est supprimé. Excluez ensuite `.tidhold-sync` dans l'autre logiciel. |
| **Dossier absent de Tidhold** | Il y a été renommé ou supprimé. Remettez-le en place, ou choisissez-en un autre avec **Dossiers > Modifier**. Vos fichiers restent sur l'ordinateur. S'il a été renommé, le dossier principal le télécharge aussi, sous son nouveau nom. |
| La fenêtre est lente ou saccadée | Cochez **Afficher la fenêtre avec la carte graphique** dans les réglages, puis quittez Tidhold Sync et relancez-le. |
| Un fichier supprimé directement sur le disque du serveur revient | C'est voulu : Tidhold Sync le prend pour un fichier perdu. Supprimez-le dans Tidhold. |

L'application note ses erreurs dans `journal.log`, dans `%LOCALAPPDATA%\tidhold-sync` sous Windows et dans
`~/.local/share/tidhold-sync` sous Linux.
