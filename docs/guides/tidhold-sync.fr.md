# Synchroniser un dossier avec Tidhold Sync

[Documentation](../README.fr.md) · [English version](tidhold-sync.md)

Tidhold Sync garde un dossier de votre ordinateur identique à vos fichiers Tidhold. Vous travaillez dans ce dossier
comme dans n'importe quel autre, même sans connexion. Les changements partent tout seuls, et ceux de vos autres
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
3. Choisissez le dossier de l'ordinateur, puis cliquez sur **Relier**.

Si le dossier contient déjà des fichiers, rien n'est supprimé. Tidhold Sync compare les deux côtés, envoie ce qui manque
au serveur et reçoit ce qui manque à l'ordinateur. Un fichier différent des deux côtés est gardé en double.

La première version synchronise vos propres fichiers. Les dossiers que d'autres partagent avec vous n'en font pas
partie.

## Suivre la synchronisation

![Une synchronisation en cours](../images/sync/moving.fr.png)

L'écran principal montre le nombre de fichiers et le volume déjà transférés, le fichier en cours, la vitesse et le temps
restant. Au début, il affiche **Comparaison des fichiers…** sans pourcentage : le total n'est connu qu'une fois les deux
côtés comparés.

Fermer la fenêtre n'arrête rien. Tidhold Sync continue derrière son icône, près de l'horloge. Pour l'arrêter vraiment,
choisissez **Quitter** dans le menu de cette icône ou dans les réglages.

## Quand un fichier demande votre avis

![Les fichiers à vérifier](../images/sync/review.fr.png)

L'écran **À vérifier** réunit trois situations :

- **Modifiés des deux côtés.** Le même fichier a changé sur deux appareils avant qu'ils ne se synchronisent. Les deux
  versions sont là, et le nom de la seconde contient `conflict`, l'ordinateur et la date. Ouvrez-les, puis choisissez
  celle à garder. L'autre va dans la corbeille.
- **Suppressions en attente.** Beaucoup de fichiers ont disparu d'un coup. Tidhold Sync s'arrête et vous demande votre
  accord, car il s'agit parfois d'une erreur ou d'un disque débranché.
- **Non synchronisés.** Le fichier est ouvert dans un autre programme, le disque est plein, ou son nom n'est pas permis
  par l'un des deux systèmes. La raison est indiquée sous son nom.

## Retrouver un fichier supprimé ou remplacé

- **Supprimé ou remplacé par la synchronisation sur cet ordinateur :** il reste 30 jours dans `.tidhold-sync/trash`, un
  dossier caché à l'intérieur du dossier synchronisé.
- **Supprimé sur le serveur :** ouvrez la **Corbeille** de Tidhold et cliquez sur **Restaurer**.
- **Remplacé sur le serveur :** ouvrez les **Versions** du fichier dans Tidhold.

## Régler l'application

![Les réglages](../images/sync/settings.fr.png)

- **Dossiers synchronisés :** décochez un dossier pour ne plus le mettre à jour. Il reste tel quel des deux côtés.
- **Démarrer Tidhold Sync à l'ouverture de la session :** l'application démarre alors sans montrer sa fenêtre.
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

N'utilisez pas l'application et `tidhold-sync` en même temps sur le même compte : le second qui démarre s'arrête et le
signale.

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
| **Mot de passe d'application refusé** | Créez-en un nouveau dans Tidhold, pour le même dossier, et donnez-le dans les réglages. |
| **Dossier introuvable** | Rebranchez le disque, ou remettez le dossier à sa place. Rien n'est supprimé en attendant. |
| Un fichier supprimé directement sur le disque du serveur revient | C'est voulu : Tidhold Sync le prend pour un fichier perdu. Supprimez-le dans Tidhold. |

L'application note ses erreurs dans `journal.log`, dans `%LOCALAPPDATA%\tidhold-sync` sous Windows et dans
`~/.local/share/tidhold-sync` sous Linux.
