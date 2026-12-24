# Passer de Nextcloud à Tidhold

La commande `tidholdctl import-nextcloud` transfère un compte Nextcloud vers Tidhold : ses fichiers avec leurs dates,
ses agendas et ses carnets d'adresses, son nom affiché et son adresse e-mail. Si le compte Tidhold n'existe pas, la
commande le crée et affiche un lien qui permet à son titulaire de choisir un mot de passe. Transférez les comptes un par
un. La commande ne fait que lire Nextcloud, qui reste tel qu'il était.

## Ce qui est transféré, et ce qui ne l'est pas

| Transféré | Non transféré |
|-----------|---------------|
| Les fichiers et dossiers qui appartiennent au compte, avec leurs dates | Le mot de passe et les seconds facteurs : le titulaire choisit un nouveau mot de passe grâce au lien |
| Les agendas et carnets d'adresses qui appartiennent au compte, avec leur nom et leur couleur | Les fichiers, agendas et carnets d'adresses que d'autres ont partagés avec le compte : l'import de leur propriétaire les apporte |
| Le nom affiché et l'adresse e-mail | Les partages, les liens publics, la corbeille, les versions, les commentaires et les étiquettes |
| | Les dossiers de groupe, les stockages externes et l'agenda des anniversaires que Nextcloud tire des contacts |

Une fois l'import terminé, refaites dans Tidhold les partages qui existaient dans Nextcloud.

## Avant de commencer

- **Un mot de passe d'application pour chaque compte.** Dans Nextcloud, le titulaire du compte ouvre
  **Paramètres personnels**, puis **Sécurité**, et crée un mot de passe d'application en bas de la page. Quand des
  seconds facteurs sont activés, l'import refuse le mot de passe habituel. Un mot de passe d'application, lui, se
  révoque une fois l'import terminé.
- **Un accès du serveur Tidhold à Nextcloud.** La commande s'exécute sur le serveur Tidhold, en root, et lit Nextcloud
  par son adresse. Le service Tidhold lui-même reste sans accès à Internet.
- **L'adresse du lien.** Renseignez `Tidhold:Releases:PublicAddress` dans `/etc/tidhold/tidholdctl.json`, par exemple
  `https://cloud.example.org`, pour que la commande affiche le lien en entier. Sans ce réglage, elle n'en affiche que la
  fin.
- **De la place sur le disque** pour les fichiers du compte, à l'emplacement de stockage de son dossier personnel.

## Importer un compte

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana
```

La commande demande le mot de passe d'application et ne l'affiche pas pendant la saisie. Un script peut le fournir dans
la variable d'environnement `TIDHOLD_NEXTCLOUD_PASSWORD`, ou sur l'entrée standard. La commande ne l'accepte jamais sur
la ligne de commande, que tous les comptes de la machine peuvent lire.

Pour remplir un compte Tidhold qui porte un autre nom, ajoutez `--into` suivi de ce nom :

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana --into ana.martin
```

Si un compte de ce nom existe déjà dans Tidhold, l'import le complète. Vérifiez qu'il appartient à la même personne. Ce
compte garde son mot de passe, ses seconds facteurs et ses fichiers. Si vous joignez Nextcloud en `http` simple sur le
réseau local, ajoutez `--allow-http`, car le mot de passe d'application circule alors sans chiffrement.

## Ce que la commande affiche

1. Le lien du nouveau compte, que vous transmettez vous-même à son titulaire. Il ne sert qu'une fois et reste valable
   7 jours par défaut (`Tidhold:Migration:InvitationLinkLifetime`). Celui qui le possède peut prendre le compte : ne
   l'envoyez donc pas par e-mail.
2. Une ligne pour chaque agenda et chaque carnet d'adresses, avec le nombre d'entrées importées, mises à jour,
   inchangées et refusées.
3. Les fichiers qui n'ont pas été copiés, avec la raison, puis le nombre de fichiers copiés, déjà présents, conservés,
   ignorés et en échec.

## Relancer la commande

Vous pouvez relancer la commande autant de fois que nécessaire, par exemple après une première tentative interrompue ou
après avoir renommé des fichiers dans Nextcloud :

- Un fichier déjà présent dans Tidhold avec la même taille et la même date est ignoré.
- Un fichier différent qui porte le même nom reste tel quel dans Tidhold, et la commande le signale.
- Les entrées d'agenda et de carnet sont reconnues par leur identifiant, donc aucune n'est ajoutée deux fois.

## Fichiers ignorés

| Raison | Que faire |
|--------|-----------|
| Le nom contient `< > : " \| ? *`, se termine par un point ou une espace, ou désigne un périphérique Windows, comme `con.txt` | Renommez-le dans Nextcloud et relancez l'import |
| Un lien porte ce nom dans le dossier personnel Tidhold | Supprimez le lien dans Tidhold, puis relancez l'import |
| Partagé avec le compte ou monté dans Nextcloud | L'import de son propriétaire l'apporte |
| Plus gros que la place restante dans le quota du compte | Augmentez le quota dans l'administration, puis relancez l'import |
| Situé à plus de 64 niveaux de dossiers (`Tidhold:Migration:MaximumFolderDepth`) | Remontez-le dans Nextcloud, ou augmentez le réglage |

## Un agenda ou un carnet laissé de côté

Une requête transporte tous les agendas et carnets d'adresses, jusqu'à 64 Mio au total
(`Tidhold:Migration:MaximumRequestBytes`). La commande laisse de côté celui qui ferait dépasser cette taille, et affiche
son nom. Exportez-le depuis Nextcloud en fichier `.ics` ou `.vcf`, puis importez-le dans l'écran
**Agendas et contacts** de Tidhold. Voir [Agendas et contacts](calendars-and-contacts.fr.md).

## Après l'import

- Transmettez son lien à chaque titulaire et vérifiez avec lui que ses fichiers sont là.
- Révoquez le mot de passe d'application dans Nextcloud, sous **Paramètres personnels**, **Sécurité**. Pendant la copie,
  le compte de service de Tidhold pouvait le lire.
- Faites pointer les téléphones et les ordinateurs vers Tidhold. [Agendas et contacts](calendars-and-contacts.fr.md) et
  [Sauvegarder les photos d'un téléphone](photo-backup.fr.md) expliquent comment faire.
