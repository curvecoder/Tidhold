# Miniatures et aperçus des documents

[Documentation](../README.fr.md) · [English version](previews.md)

Dans un dossier, Tidhold montre les images en miniature et ouvre les documents sans les télécharger, sous forme
d'aperçus PDF (ADR 0011). Les miniatures et les fichiers PDF fonctionnent sans rien régler. Pour les documents
bureautiques (Word, Excel, PowerPoint, OpenDocument), il faut installer LibreOffice sur le serveur.

## Miniatures

Les images JPEG, PNG, WebP, GIF, TIFF et AVIF ont une miniature. Les photos HEIC d'un iPhone n'en ont pas, car la
version de libvips fournie avec Tidhold ne décode pas le HEVC.

Les miniatures sont des images WebP de 256 pixels au maximum, conservées dans un dossier de cache (`cache/thumbnails`,
dans le dossier de données, par défaut). Vous pouvez vider ce cache à tout moment : Tidhold recrée chaque miniature
quand quelqu'un la demande.

Une image piégée ne doit pas donner accès au serveur. Tidhold fabrique donc chaque miniature dans un processus à part,
qui ne reçoit qu'une copie de l'image (ADR 0018). Si bubblewrap fonctionne sur la machine, ce processus est en plus
enfermé dans un bac à sable, sans réseau et sans rien voir d'autre que l'image. `get-tidhold.sh` s'en charge : il
installe `/usr/local/bin/tidhold-thumbnail` et règle `Tidhold:Thumbnails:SandboxCommand` sur ce fichier, dans
`/etc/systemd/system/tidhold.service.d/thumbnails.conf`.

Quand vous modifiez le conteneur, vérifiez que le bac à sable fonctionne toujours :

```bash
bwrap --ro-bind / / --unshare-all true && echo "bac à sable disponible"
systemctl show tidhold -p Environment
```

Si les miniatures n'apparaissent plus, cherchez l'image en cause dans `journalctl -u tidhold`. La raison y figure :
délai dépassé, bac à sable qui ne démarre pas ou fichier non pris en charge. La page Administration, Diagnostic montre
aussi le dernier échec, pour une miniature ou un aperçu, avec sa raison.

## Photos, vidéos et musique dans le navigateur

La galerie et la visionneuse affichent les photos et lisent les vidéos et la musique directement dans le navigateur
(ADR 0033). Tout dépend donc de ce que le navigateur sait lire. La plupart lisent le MP4 (H.264) et le WebM, mais pas
les photos HEIC ni certaines vidéos MOV. Ces fichiers peuvent toujours être téléchargés depuis la visionneuse.

Pour choisir les fichiers concernés, modifiez `Tidhold:MediaTypes`. Ce réglage associe à chaque extension le type de
contenu envoyé au navigateur. Il n'accepte que des types image, vidéo et audio, jamais SVG.

Un visiteur qui ouvre un lien public voit les mêmes miniatures et lit les mêmes fichiers. Si le lien limite le nombre de
téléchargements, il ne peut que télécharger.

Quand Tidhold n'arrive pas à créer une miniature, il ne réessaie pas tant que le fichier n'a pas changé. Pour toutes les
retenter, supprimez le dossier du cache.

## Activer l'aperçu des documents bureautiques

1. Installez LibreOffice dans le conteneur, sans interface graphique :

   ```bash
   apt install --no-install-recommends libreoffice-writer libreoffice-calc libreoffice-impress
   ```

2. Donnez son chemin à Tidhold dans `/etc/tidhold/tidhold.json`, sous `Tidhold`, ou dans la variable d'environnement
   `Tidhold__Previews__LibreOfficePath` :

   ```json
   "Previews": { "LibreOfficePath": "/usr/bin/soffice" }
   ```

3. Redémarrez Tidhold. S'il refuse de démarrer, le chemin ne mène à aucun fichier : le message nomme le réglage à
   corriger.

Prévoyez 1 Go de mémoire pour le conteneur. Une conversion occupe de 100 à 200 Mo tant qu'elle dure. Par défaut, Tidhold
n'en fait qu'une à la fois (`MaximumConcurrentConversions`).

## Isoler LibreOffice

Un document peut citer d'autres fichiers ou des adresses. En le convertissant, LibreOffice risque de les lire et de
recopier leur contenu dans le PDF. Comme ces documents viennent des utilisateurs, Tidhold prend plusieurs précautions :

- LibreOffice n'ouvre jamais les dossiers des utilisateurs. Il travaille sur une copie, dans un dossier propre à chaque
  conversion.
- Le profil que Tidhold lui fournit désactive les macros, Java et la mise à jour des liens.
- LibreOffice ne reçoit aucune des variables d'environnement de Tidhold. Les réglages passés par ce moyen, secrets
  compris, lui restent inconnus.

Cela ne suffit pas sur un serveur ouvert sur Internet, car LibreOffice s'exécute sous le compte de Tidhold et pourrait
lire tout ce que ce compte peut lire. Enfermez-le dans un bac à sable qui ne voit que le dossier de conversion et n'a
pas de réseau. `get-tidhold.sh` le fait pour vous et teste le résultat dans le service
([durcissement](hardening.fr.md#5-bacs-à-sable-des-miniatures-et-des-aperçus-office)). Pour le faire à la main,
installez bubblewrap et l'enveloppe `deploy/libreoffice/tidhold-soffice` :

```bash
apt install bubblewrap
install -m 755 deploy/libreoffice/tidhold-soffice /usr/local/bin/tidhold-soffice
```

Réglez ensuite `"LibreOfficePath": "/usr/local/bin/tidhold-soffice"`, puis ouvrez l'aperçu d'un fichier `.docx` pour
vérifier. Dans un conteneur LXC non privilégié, bubblewrap signale parfois qu'il ne peut pas créer d'espace de noms.
Activez alors l'option `nesting=1` du conteneur dans Proxmox.

Quand une conversion échoue, la page d'aperçu dit que l'aperçu n'a pas pu être créé. Pour en connaître la raison, ouvrez
Administration, Diagnostic, ou lisez le journal : vous y trouvez les dernières lignes écrites par LibreOffice ou
bubblewrap. Certains types de fichier n'ont pas d'aperçu du tout, et la page le dit aussi. Par l'API, une conversion
ratée répond `422`, et un type sans aperçu `415`.

Ajoutez une seconde protection : interdisez au compte de Tidhold d'ouvrir des connexions vers l'extérieur. Tidhold
lui-même n'en ouvre aucune, sauf si vous avez activé des alertes ou des notifications qui passent par Internet : cette
règle les bloquerait. Avec nftables, pour un compte nommé `tidhold` :

```bash
nft add table inet tidhold
nft add chain inet tidhold output '{ type filter hook output priority 0; }'
nft add rule inet tidhold output meta skuid tidhold ct state new oif != lo drop
```

Le proxy continue de recevoir ses réponses, car c'est lui qui a ouvert la connexion : la règle ne bloque que les
nouvelles. Elle ne ferme pas la boucle locale du serveur, mais le bac à sable décrit plus haut s'en charge pour
LibreOffice.

## Tenir libvips et LibreOffice à jour

Ces deux logiciels lisent des fichiers que toute personne qui a un compte peut envoyer. Leurs failles comptent donc
autant que celles de Tidhold. Mettez LibreOffice à jour avec le reste du système (`apt upgrade`), au moins une fois par
mois. libvips, lui, est mis à jour avec Tidhold.
