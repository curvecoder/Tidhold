# Miniatures et aperçus des documents

Tidhold affiche des miniatures des images et des aperçus PDF des documents (ADR 0011). Les miniatures et les fichiers PDF
fonctionnent sans réglage. Les documents bureautiques (Word, Excel, PowerPoint, OpenDocument) demandent LibreOffice sur
le serveur.

## Miniatures

Les miniatures sont faites par libvips, fourni avec Tidhold. Ce sont des images WebP d'au plus 256 pixels, gardées dans le
dossier de cache (`cache/thumbnails` dans le dossier de données par défaut). Le cache peut être supprimé à tout moment ;
les miniatures sont refaites à la demande suivante.

Les photos prises en HEIC sur un iPhone n'ont pas de miniature : le libvips fourni ne décode pas le HEVC. JPEG, PNG,
WebP, GIF, TIFF et AVIF en ont une.

Chaque miniature est faite par un processus à part, qui voit la copie d'une image et rien d'autre du serveur (ADR 0018).
Quand bubblewrap peut créer un bac à sable sur la machine, `get-tidhold.sh` installe `/usr/local/bin/tidhold-thumbnail`
et y fait pointer `Tidhold:Thumbnails:SandboxCommand`, dans `/etc/systemd/system/tidhold.service.d/thumbnails.conf` : le
processus n'a alors pas de réseau et ne voit que l'image. Pour le vérifier après un changement du conteneur :

```bash
bwrap --ro-bind / / --unshare-all true && echo "bac à sable disponible"
systemctl show tidhold -p Environment
```

Si les miniatures n'apparaissent plus, `journalctl -u tidhold` nomme l'image et la raison (délai dépassé, bac à sable qui
ne démarre pas, fichier non pris en charge).

## Photos, vidéos et musique dans le navigateur

La vue galerie et la visionneuse affichent les photos et lisent les vidéos et la musique dans le navigateur (ADR 0033).
Les fichiers concernés sont fixés par `Tidhold:MediaTypes`, extension par extension, avec le type de contenu envoyé pour
chacune. Seuls les types image, vidéo et audio sont acceptés, jamais SVG. Le navigateur lit ce qu'il sait lire : la
plupart lisent le MP4 (H.264) et le WebM, mais pas les photos HEIC ni certaines vidéos MOV ; celles-ci se téléchargent
depuis la visionneuse.

Par un lien public, les mêmes fichiers s'ouvrent dans le navigateur et affichent une miniature, sauf si le lien a une
limite de téléchargements : un tel lien ne propose que des téléchargements. Une miniature qui a échoué n'est pas retentée
tant que le fichier ne change pas ; supprimer le dossier du cache les fait toutes retenter.

## Activer les aperçus des documents bureautiques

1. Installer LibreOffice dans le conteneur, sans ses parties graphiques :

   ```bash
   apt install --no-install-recommends libreoffice-writer libreoffice-calc libreoffice-impress
   ```

2. Renseigner son chemin dans `appsettings.json` (ou la variable d'environnement `Tidhold__Previews__LibreOfficePath`) :

   ```json
   "Previews": { "LibreOfficePath": "/usr/bin/soffice" }
   ```

3. Redémarrer Tidhold. Si le chemin ne désigne aucun fichier, Tidhold ne démarre pas et nomme le réglage.

Chaque conversion coûte 100 à 200 Mo de mémoire pendant qu'elle tourne ; les conversions se font une à une par défaut
(`MaximumConcurrentConversions`). Un conteneur de 1 Go de mémoire suffit.

## Isoler LibreOffice

LibreOffice ouvre des documents envoyés par les utilisateurs. Un document peut renvoyer vers d'autres fichiers ou des
adresses, que LibreOffice peut lire pendant la conversion et recopier dans le PDF. Tidhold déjà :

- copie chaque document dans son propre dossier de conversion, si bien que LibreOffice ne lit jamais directement les dossiers des utilisateurs ;
- donne à LibreOffice un profil qui désactive les macros, Java et la mise à jour des liens ;
- ne transmet à LibreOffice aucune de ses variables d'environnement : les réglages passés ainsi (secrets compris) restent chez Tidhold.

LibreOffice tourne toutefois sous l'utilisateur de Tidhold et pourrait lire tout fichier accessible à cet utilisateur.
Sur un serveur ouvert sur Internet, faites-le tourner dans un bac à sable qui ne voit que le dossier de conversion et n'a
pas de réseau. `deploy/libreoffice/tidhold-soffice` le fait avec bubblewrap :

```bash
apt install bubblewrap
install -m 755 deploy/libreoffice/tidhold-soffice /usr/local/bin/tidhold-soffice
```

puis renseignez `"LibreOfficePath": "/usr/local/bin/tidhold-soffice"` et ouvrez l'aperçu d'un `.docx` pour vérifier.
Dans un conteneur LXC non privilégié, si bubblewrap indique qu'il ne peut pas créer d'espace de noms, activez l'option
`nesting=1` du conteneur dans Proxmox.

En seconde ligne, interdisez les nouvelles connexions sortantes à l'utilisateur sous lequel tourne Tidhold ; Tidhold
n'en ouvre lui-même aucune. Avec nftables, pour un utilisateur nommé `tidhold` :

```bash
nft add table inet tidhold
nft add chain inet tidhold output '{ type filter hook output priority 0; }'
nft add rule inet tidhold output meta skuid tidhold ct state new oif != lo drop
```

Seules les nouvelles connexions sont bloquées : les réponses au proxy partent toujours, puisqu'elles appartiennent aux connexions que le proxy a ouvertes.
Cette règle laisse ouverte la boucle locale du serveur ; le bac à sable ci-dessus la ferme pour LibreOffice.

## Tenir libvips et LibreOffice à jour

Les deux lisent des fichiers que tout titulaire d'un compte peut envoyer. libvips est mis à jour avec Tidhold. Mettre à
jour LibreOffice avec le système (`apt upgrade`) au moins une fois par mois.
