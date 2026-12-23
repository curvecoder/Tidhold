# Miniatures et aperçus des documents

Tidhold affiche des miniatures des images et des aperçus PDF des documents (ADR 0011). Les miniatures et les fichiers
PDF fonctionnent sans aucun réglage. Pour les documents bureautiques (Word, Excel, PowerPoint, OpenDocument), il faut
installer LibreOffice sur le serveur.

## Miniatures

Les miniatures sont produites par libvips, fourni avec Tidhold. Ce sont des images WebP de 256 pixels au maximum,
conservées dans le dossier de cache (par défaut, `cache/thumbnails` dans le dossier de données). Vous pouvez supprimer
ce cache à tout moment : chaque miniature est recréée la prochaine fois qu'elle est demandée.

Les photos prises au format HEIC sur un iPhone n'ont pas de miniature, car la version de libvips fournie ne décode pas
le HEVC. Les formats JPEG, PNG, WebP, GIF, TIFF et AVIF en ont une.

Chaque miniature est produite par un processus distinct, qui ne voit qu'une copie de l'image et rien d'autre du
serveur (ADR 0018). Si bubblewrap peut créer un bac à sable sur la machine, `get-tidhold.sh` installe
`/usr/local/bin/tidhold-thumbnail` et règle `Tidhold:Thumbnails:SandboxCommand` sur ce fichier, dans
`/etc/systemd/system/tidhold.service.d/thumbnails.conf`. Le processus n'a alors pas de réseau et ne voit que l'image.
Après une modification du conteneur, vérifiez que c'est toujours le cas :

```bash
bwrap --ro-bind / / --unshare-all true && echo "bac à sable disponible"
systemctl show tidhold -p Environment
```

Si les miniatures n'apparaissent plus, `journalctl -u tidhold` indique l'image concernée et la raison : délai dépassé,
bac à sable qui ne démarre pas ou fichier non pris en charge. Administration, Diagnostic affiche le dernier aperçu ou la
dernière miniature en échec, avec sa raison.

## Photos, vidéos et musique dans le navigateur

La galerie et la visionneuse affichent les photos et lisent les vidéos et la musique dans le navigateur (ADR 0033). Les
fichiers qu'elles ouvrent sont définis par `Tidhold:MediaTypes`, extension par extension, avec le type de contenu
envoyé pour chacune. Seuls les types image, vidéo et audio sont acceptés, jamais SVG. Le navigateur lit ce qu'il sait
lire. La plupart lisent le MP4 (H.264) et le WebM, mais pas les photos HEIC ni certaines vidéos MOV. Ces fichiers
restent téléchargeables depuis la visionneuse.

Par un lien public, les mêmes fichiers s'ouvrent dans le navigateur et ont une miniature, sauf si le lien limite le
nombre de téléchargements : un tel lien ne propose que le téléchargement. Une miniature qui a échoué n'est pas
redemandée tant que le fichier n'a pas changé. Si vous supprimez le dossier du cache, toutes les miniatures sont de
nouveau tentées.

## Activer l'aperçu des documents bureautiques

1. Installez LibreOffice dans le conteneur, sans ses composants graphiques :

   ```bash
   apt install --no-install-recommends libreoffice-writer libreoffice-calc libreoffice-impress
   ```

2. Indiquez son chemin dans `appsettings.json` (ou dans la variable d'environnement
   `Tidhold__Previews__LibreOfficePath`) :

   ```json
   "Previews": { "LibreOfficePath": "/usr/bin/soffice" }
   ```

3. Redémarrez Tidhold. Si le chemin ne mène à aucun fichier, Tidhold refuse de démarrer et indique le réglage en cause.

Chaque conversion occupe 100 à 200 Mo de mémoire pendant son exécution. Par défaut, les conversions se font une par une
(`MaximumConcurrentConversions`). Un conteneur doté de 1 Go de mémoire suffit.

## Isoler LibreOffice

LibreOffice ouvre des documents envoyés par les utilisateurs. Or un document peut faire référence à d'autres fichiers
ou à des adresses, que LibreOffice risque de lire pendant la conversion et de recopier dans le PDF. Tidhold prend déjà
plusieurs précautions :

- il copie chaque document dans un dossier de conversion qui lui est propre : LibreOffice ne lit donc jamais
  directement les dossiers des utilisateurs ;
- il fournit à LibreOffice un profil qui désactive les macros, Java et la mise à jour des liens ;
- il ne transmet à LibreOffice aucune de ses variables d'environnement : les réglages passés par ce moyen, secrets
  compris, restent du côté de Tidhold.

LibreOffice s'exécute toutefois sous le compte de Tidhold, et pourrait lire tous les fichiers accessibles à ce compte.
Sur un serveur ouvert sur Internet, exécutez-le dans un bac à sable qui ne voit que le dossier de conversion et n'a pas
de réseau. C'est ce que fait `deploy/libreoffice/tidhold-soffice`, avec bubblewrap :

```bash
apt install bubblewrap
install -m 755 deploy/libreoffice/tidhold-soffice /usr/local/bin/tidhold-soffice
```

Réglez ensuite `"LibreOfficePath": "/usr/local/bin/tidhold-soffice"`, puis ouvrez l'aperçu d'un fichier `.docx` pour
vérifier. Dans un conteneur LXC non privilégié, si bubblewrap signale qu'il ne peut pas créer d'espace de noms, activez
l'option `nesting=1` du conteneur dans Proxmox. `get-tidhold.sh` fait tout cela et teste le bac à sable
dans le service ([durcissement](hardening.fr.md#5-bacs-à-sable-des-miniatures-et-des-aperçus-office)).

Quand une conversion échoue, la page d'aperçu indique que l'aperçu n'a pas pu être créé. La raison, avec les dernières
lignes écrites par LibreOffice ou bubblewrap, va dans le journal et dans Administration, Diagnostic. Pour un type de
fichier sans aperçu, la page le dit simplement. Par l'API, le premier cas répond `422` et le second `415`.

Comme seconde protection, interdisez les nouvelles connexions sortantes au compte sous lequel s'exécute Tidhold.
Tidhold lui-même n'en ouvre aucune. Avec nftables, pour un compte nommé `tidhold` :

```bash
nft add table inet tidhold
nft add chain inet tidhold output '{ type filter hook output priority 0; }'
nft add rule inet tidhold output meta skuid tidhold ct state new oif != lo drop
```

Seules les nouvelles connexions sont bloquées. Les réponses au proxy partent toujours, puisqu'elles appartiennent à des
connexions ouvertes par le proxy. Cette règle laisse ouverte la boucle locale du serveur, mais le bac à sable décrit
plus haut la ferme pour LibreOffice.

## Tenir libvips et LibreOffice à jour

Ces deux logiciels lisent des fichiers que tout titulaire d'un compte peut envoyer. libvips est mis à jour en même
temps que Tidhold. Mettez à jour LibreOffice avec le reste du système (`apt upgrade`), au moins une fois par mois.
