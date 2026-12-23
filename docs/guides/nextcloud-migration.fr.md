# Passer de Nextcloud à Tidhold

`tidholdctl import-nextcloud` transfère un compte Nextcloud vers Tidhold : ses fichiers avec leurs dates, ses agendas et
carnets d'adresses, son nom affiché et son adresse e-mail. Si le compte Tidhold n'existe pas encore, la commande le crée et
affiche un lien qui permet à son titulaire de choisir un mot de passe. Les comptes se transfèrent un par un. Nextcloud est
seulement lu et n'est pas modifié.

## Ce qui est transféré, et ce qui ne l'est pas

| Transféré | Non transféré |
|-----------|---------------|
| Les fichiers et dossiers qui appartiennent au compte, avec leurs dates | Le mot de passe et les seconds facteurs : le titulaire choisit un nouveau mot de passe grâce au lien |
| Les agendas et carnets d'adresses qui appartiennent au compte, avec leur nom et leur couleur | Les fichiers, agendas et carnets que d'autres ont partagés avec le compte : c'est l'import de leur propriétaire qui les apporte |
| Le nom affiché et l'adresse e-mail | Les partages, les liens publics, la corbeille, les versions, les commentaires et les étiquettes |
| | Les dossiers de groupe, les stockages externes et l'agenda des anniversaires que Nextcloud tire des contacts |

Une fois l'import fait, recréez dans Tidhold les partages qui existaient dans Nextcloud.

## Avant de commencer

- **Un mot de passe d'application par compte.** Dans Nextcloud, le titulaire du compte ouvre **Paramètres personnels**,
  puis **Sécurité**, et crée un mot de passe d'application en bas de la page. L'import refuse le mot de passe habituel
  quand des seconds facteurs sont actifs, et un mot de passe d'application se révoque une fois l'import terminé.
- **Un accès du serveur Tidhold à Nextcloud.** La commande s'exécute sur le serveur Tidhold, en root, et lit Nextcloud à
  son adresse. Le service Tidhold, lui, reste sans accès à Internet.
- **L'adresse à mettre dans le lien.** Renseignez `Tidhold:Releases:PublicAddress` dans `/etc/tidhold/tidholdctl.json`,
  par exemple `https://cloud.example.org`, pour que la commande affiche le lien complet. Sans ce réglage, elle n'en
  affiche que la fin.
- **De la place sur le disque** pour les fichiers du compte, à l'emplacement de stockage de son dossier personnel.

## Importer un compte

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana
```

La commande demande le mot de passe d'application sans l'afficher pendant la saisie. Un script peut le fournir dans la
variable d'environnement `TIDHOLD_NEXTCLOUD_PASSWORD`, ou sur l'entrée standard. Il n'est jamais accepté sur la ligne de
commande, que tous les comptes de la machine peuvent lire.

Pour remplir un compte Tidhold qui porte un autre nom, ajoutez `--into` suivi de ce nom :

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana --into ana.martin
```

Si un compte de ce nom existe déjà dans Tidhold, l'import le complète : vérifiez qu'il appartient bien à la même personne.
Il garde son mot de passe, ses seconds facteurs et ses fichiers. Pour un Nextcloud joint en `http`
simple sur le réseau local, il faut ajouter `--allow-http`, puisque le mot de passe d'application circule alors en clair.

## Ce que la commande affiche

1. Le lien du nouveau compte, à transmettre vous-même à son titulaire. Il ne sert qu'une fois et reste valable 7 jours
   par défaut (`Tidhold:Migration:InvitationLinkLifetime`). Quiconque le possède peut prendre le compte : ne l'envoyez
   pas par e-mail.
2. Une ligne par agenda et par carnet d'adresses, avec le nombre d'entrées importées, mises à jour, inchangées et
   refusées.
3. Les fichiers qui n'ont pas été copiés, avec la raison, puis le nombre de fichiers copiés, déjà présents, conservés,
   ignorés et en échec.

## Relancer la commande

La commande peut être relancée autant de fois que nécessaire, par exemple après une première tentative interrompue ou
après avoir renommé des fichiers dans Nextcloud :

- Un fichier déjà présent dans Tidhold avec la même taille et la même date n'est pas copié à nouveau.
- Un fichier différent portant le même nom reste tel qu'il est dans Tidhold, et il est signalé.
- Les entrées d'agenda et de carnet sont reconnues à leur identifiant, si bien qu'aucune n'est ajoutée deux fois.

## Fichiers ignorés

| Raison | Que faire |
|--------|-----------|
| Le nom contient `< > : " \| ? *`, se termine par un point ou une espace, ou désigne un périphérique Windows, comme `con.txt` | Renommez-le dans Nextcloud et relancez l'import |
| Un lien porte ce nom dans le dossier personnel Tidhold | Supprimez le lien dans Tidhold, puis relancez l'import |
| Partagé avec le compte ou monté dans Nextcloud | C'est l'import de son propriétaire qui l'apporte |
| Plus gros que la place que laisse le quota du compte | Augmentez le quota dans l'administration, puis relancez l'import |
| Situé à plus de 64 niveaux de dossiers (`Tidhold:Migration:MaximumFolderDepth`) | Remontez-le dans Nextcloud, ou augmentez le réglage |

## Un agenda ou un carnet laissé de côté

La demande transporte tous les agendas et carnets d'adresses, dans la limite de 64 Mio au total
(`Tidhold:Migration:MaximumRequestBytes`). Celui qui ferait dépasser cette taille est laissé de côté, et son nom est
affiché. Exportez-le depuis Nextcloud en fichier `.ics` ou `.vcf`, puis importez-le dans l'écran **Agendas et contacts**
de Tidhold. Voir [Agendas et contacts](calendars-and-contacts.fr.md).

## Après l'import

- Transmettez son lien à chaque titulaire et vérifiez avec lui que ses fichiers sont bien là.
- Révoquez le mot de passe d'application dans Nextcloud, sous **Paramètres personnels**, **Sécurité**. Pendant la copie,
  le compte de service de Tidhold pouvait le lire.
- Configurez les téléphones et les ordinateurs pour Tidhold : [Agendas et contacts](calendars-and-contacts.fr.md) et
  [Sauvegarder les photos d'un téléphone](photo-backup.fr.md) expliquent comment faire.
