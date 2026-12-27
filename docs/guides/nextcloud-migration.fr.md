# Passer de Nextcloud à Tidhold

[Documentation](../README.fr.md) · [English version](nextcloud-migration.md)

La commande `tidholdctl import-nextcloud` copie un compte Nextcloud dans Tidhold : ses fichiers avec leurs dates, ses
agendas, ses carnets d'adresses, son nom affiché et son adresse e-mail. Elle crée le compte Tidhold s'il n'existe pas
encore, et affiche un lien pour que la personne choisisse son mot de passe.

Lancez-la une fois par compte. Nextcloud reste tel qu'il était, car la commande ne fait que le lire.

## Ce qui est transféré, et ce qui ne l'est pas

| Transféré | Non transféré |
|-----------|---------------|
| Les fichiers et dossiers qui appartiennent au compte, avec leurs dates | Le mot de passe et les seconds facteurs : la personne choisit un nouveau mot de passe grâce au lien |
| Les agendas et carnets d'adresses qui appartiennent au compte, avec leur nom et leur couleur | Les fichiers, agendas et carnets d'adresses que d'autres partagent avec le compte : ils arrivent avec le compte de leur propriétaire |
| Le nom affiché et l'adresse e-mail | Les partages, les liens publics, la corbeille, les versions, les commentaires et les étiquettes |
| | Les dossiers de groupe, les stockages externes et l'agenda des anniversaires que Nextcloud tire des contacts |

Une fois tous les comptes importés, refaites dans Tidhold les partages qui existaient dans Nextcloud.

## Avant de commencer

- **Un mot de passe d'application pour chaque compte.** Dans Nextcloud, la personne ouvre **Paramètres personnels**,
  puis **Sécurité**, et crée un mot de passe d'application en bas de la page. Son mot de passe habituel ne marche pas si
  elle utilise des seconds facteurs. De plus, un mot de passe d'application peut être révoqué une fois l'import terminé.
- **Un accès du serveur Tidhold à Nextcloud.** Vous lancez la commande sur le serveur Tidhold, en root. C'est elle qui
  se connecte à Nextcloud. Le service Tidhold, lui, reste sans accès à Internet.
- **L'adresse du lien.** Pour que la commande affiche le lien en entier, indiquez l'adresse de Tidhold dans
  `/etc/tidhold/tidholdctl.json`, avec le réglage `Tidhold:Releases:PublicAddress`, par exemple
  `https://cloud.example.org`. Sinon, elle n'affiche que la fin du lien.
- **De la place sur le disque.** Les fichiers du compte iront dans l'emplacement de stockage de son dossier personnel.

## Importer un compte

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana
```

La commande vous demande le mot de passe d'application, qui ne s'affiche pas quand vous le saisissez. Dans un script,
donnez-le par la variable d'environnement `TIDHOLD_NEXTCLOUD_PASSWORD` ou sur l'entrée standard. Vous ne pouvez pas
l'écrire sur la ligne de commande, car tous les comptes de la machine pourraient le lire.

Si le compte Tidhold porte un autre nom, indiquez-le après `--into` :

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana --into ana.martin
```

Si ce compte existe déjà dans Tidhold, l'import s'ajoute à ce qu'il contient. Vérifiez donc qu'il appartient à la même
personne. Le compte garde son mot de passe, ses seconds facteurs et ses fichiers.

Si vous joignez Nextcloud en simple `http` sur le réseau local, ajoutez `--allow-http`. Le mot de passe d'application
circule alors sans chiffrement.

## Ce que la commande affiche

1. Le lien du nouveau compte. Il ne sert qu'une fois et reste valable 7 jours par défaut
   (`Tidhold:Migration:InvitationLinkLifetime`). Donnez-le vous-même à la personne, mais pas par e-mail : quiconque
   possède ce lien peut prendre le compte.
2. Une ligne par agenda et par carnet d'adresses. Elle compte les entrées importées, mises à jour, inchangées et
   refusées.
3. Les fichiers qui n'ont pas été copiés, et pourquoi. Viennent ensuite les totaux : fichiers copiés, déjà présents,
   conservés, ignorés et en échec.

## Relancer la commande

Vous pouvez relancer la commande autant de fois que vous le voulez, par exemple si elle a été interrompue, ou si vous
avez renommé des fichiers dans Nextcloud. Elle ne crée pas de doublons :

- Un fichier déjà copié, avec la même taille et la même date, est ignoré.
- Si un fichier différent porte le même nom dans Tidhold, la commande n'y touche pas et vous le signale.
- Les entrées d'agenda et les contacts sont reconnus à leur identifiant.

## Fichiers ignorés

| Raison | Que faire |
|--------|-----------|
| Le nom contient `< > : " \| ? *`, se termine par un point ou un espace, ou est réservé par Windows, comme `con.txt` | Renommez-le dans Nextcloud, puis relancez l'import |
| Un lien symbolique porte déjà ce nom dans le dossier du compte, sur le serveur | Supprimez-le sur le disque du serveur, car Tidhold ne l'affiche pas, puis relancez l'import |
| Partagé avec le compte ou monté dans Nextcloud | Rien : il arrivera avec le compte de son propriétaire |
| Plus gros que la place restante dans le quota du compte | Augmentez le quota dans l'administration, puis relancez l'import |
| Situé à plus de 64 niveaux de dossiers (`Tidhold:Migration:MaximumFolderDepth`) | Placez-le moins profond dans Nextcloud, ou augmentez le réglage |

## Un agenda ou un carnet laissé de côté

La commande transmet tous les agendas et les carnets d'adresses à Tidhold en une seule fois, dans la limite de 64 Mio au
total (`Tidhold:Migration:MaximumRequestBytes`). Si l'un d'eux fait dépasser cette taille, elle ne l'importe pas et
affiche son nom. Exportez-le alors depuis Nextcloud dans un fichier `.ics` ou `.vcf`, puis importez-le sur l'écran
**Agendas et contacts** de Tidhold. Voir [Agendas et contacts](calendars-and-contacts.fr.md).

## Après l'import

- Donnez son lien à chaque personne et vérifiez avec elle que ses fichiers sont là.
- Dans Nextcloud, révoquez le mot de passe d'application, sous **Paramètres personnels**, **Sécurité**. C'est important,
  car le compte de service de Tidhold pouvait le lire pendant la copie.
- Réglez les téléphones et les ordinateurs pour qu'ils utilisent Tidhold. Voir
  [Agendas et contacts](calendars-and-contacts.fr.md) et [Sauvegarder les photos d'un téléphone](photo-backup.fr.md).
